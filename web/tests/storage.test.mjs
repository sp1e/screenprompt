import test from 'node:test';
import assert from 'node:assert/strict';
import { TemporaryStore, CACHE_NAME, FILE_PREFIX, lockName } from '../lib/storage.mjs';
function fakeOpfs(fault = {}) {
  const files = new Map(), leases = new Set(), writes = [];
  const locks = { async request(name, options, fn) { if (leases.has(name)) return options.ifAvailable ? fn(null) : Promise.reject(new Error('Busy')); leases.add(name); try { return await fn({ name }); } finally { leases.delete(name); } } };
  const dir = { async getFileHandle(name) { files.set(name, files.get(name) ?? new Blob()); return { async createWritable() { if (fault.create) throw new Error('create-fault'); const chunks = []; return { async write(blob) { if (fault.write) throw new Error('write-fault'); if (!writes.length) await new Promise(resolve => setTimeout(resolve, 12)); writes.push(await blob.text()); chunks.push(blob); }, async close() { if (fault.close) throw new Error('close-fault'); files.set(name, new Blob(chunks)); }, async abort() {} }; }, async getFile() { if (fault.getFile) throw new Error('getFile-fault'); const blob = files.get(name); return { size: blob.size, lastModified: 0, async text() { return blob.text(); } }; } }; }, async removeEntry(name) { files.delete(name); }, async *entries() { for (const [name, file] of files) yield [name, { kind: 'file', async getFile() { return { size: file.size, lastModified: 0 }; } }]; } };
  const store = new TemporaryStore({ navigator: { locks } }); store.dir = dir; store.mode = 'OPFS'; return { store, files, leases, writes, locks };
}
test('RAM FIFO, result ownership and total shared budget across sinks/results', async () => { const store = new TemporaryStore({ navigator: {}, ramLimit: 8, pendingLimit: 8, fileLimit: 8 }); const a = await store.createSink(); await a.append(new Blob(['1234'])); const result = await a.close(); assert.equal(store.ramBytes, 4); const b = await store.createSink(); await b.append(new Blob(['56'])); await assert.rejects(b.append(new Blob(['789'])), /Lagringsgränsen/); await b.abort(); assert.equal(store.ramBytes, 4); assert.equal(await (await result.blob()).text(), '1234'); await result.dispose(); assert.equal(store.ramBytes, 0); assert.equal(store.results.size, 0); });
test('OPFS FIFO and lease cover completed result until dispose', async () => { const { store, leases, writes, files } = fakeOpfs(); const sink = await store.createSink(); const a = sink.append(new Blob(['first'])), b = sink.append(new Blob(['second'])); await Promise.all([a, b]); const result = await sink.close(); assert.deepEqual(writes, ['first', 'second']); assert.equal(await (await result.blob()).text(), 'firstsecond'); assert.equal(leases.size, 1); assert.equal(files.size, 1); await result.dispose(); assert.equal(leases.size, 0); assert.equal(files.size, 0); });
test('pending/file bounds reject large single chunks without claiming success', async () => { const store = new TemporaryStore({ navigator: {}, pendingLimit: 2 }); const sink = await store.createSink(); await assert.rejects(sink.append(new Blob(['big'])), /Lagringsgränsen/); await assert.rejects(sink.close(), /Lagringsgränsen/); assert.equal(store.ramBytes, 0); assert.equal(store.sinks.size, 0); });
for (const key of ['create', 'write', 'close', 'getFile']) test(`OPFS ${key} fault removes only own partial and releases lock`, async () => { const { store, files, leases } = fakeOpfs({ [key]: true }); files.set('other-product-file', new Blob(['other'])); if (key === 'create') await assert.rejects(store.createSink(), /create-fault/); else { const sink = await store.createSink(); if (key === 'write') { await assert.rejects(sink.append(new Blob(['a'])), /write-fault/); await assert.rejects(sink.close(), /write-fault/); } else { await sink.append(new Blob(['a'])); await assert.rejects(sink.close(), new RegExp(`${key}-fault`)); } } assert.equal(store.sinks.size, 0); assert.equal(store.results.size, 0); assert.equal(leases.size, 0); assert.deepEqual([...files.keys()], ['other-product-file']); });
test('cleanup skips another tab active lease and foreign files', async () => { const { store, files, leases } = fakeOpfs(); const active = `${FILE_PREFIX}active.media`, abandoned = `${FILE_PREFIX}abandoned.media`; files.set(active, new Blob(['active'])); files.set(abandoned, new Blob(['old'])); files.set('foreign', new Blob(['unowned'])); leases.add(lockName(active)); await store.cleanup({ now: 8 * 86400000 }); assert.equal(files.has(active), true); assert.equal(files.has(abandoned), false); assert.equal(files.has('foreign'), true); assert.equal(CACHE_NAME, 'screenprompt-temporary-v1'); });

test('RAM abort during close does not create a result or decrement bytes twice', async () => {
  const store = new TemporaryStore({ navigator: {} }), sink = await store.createSink();
  await sink.append(new Blob(['owned']));
  const closing = sink.close(); const rejected = assert.rejects(closing, { name: 'AbortError' });
  await Promise.all([sink.abort(), sink.abort(), rejected]);
  assert.equal(sink.state, 'aborted'); assert.equal(store.ramBytes, 0); assert.equal(store.results.size, 0); assert.equal(store.sinks.size, 0);
});
for (const stage of ['write', 'close', 'getFile']) for (const late of ['resolve', 'reject']) test(`OPFS abort serializes pending ${stage} late ${late} and retains its lease until cleanup`, async () => {
  let release, fail, entered; const pending = new Promise((resolve, reject) => { release = resolve; fail = reject; }), reached = new Promise(resolve => { entered = resolve; });
  const fixture = fakeOpfs(), { store, files, leases } = fixture;
  const get = store.dir.getFileHandle.bind(store.dir); let removed = 0;
  const remove = store.dir.removeEntry.bind(store.dir); store.dir.removeEntry = async name => { removed++; await remove(name); };
  store.dir.getFileHandle = async (...args) => {
    const handle = await get(...args), writable = handle.createWritable.bind(handle), read = handle.getFile.bind(handle);
    const delay = async fn => { entered(); await pending; return fn(); };
    handle.getFile = () => stage === 'getFile' ? delay(read) : read();
    handle.createWritable = async () => { const writer = await writable(), original = writer[stage]?.bind(writer); if (original) writer[stage] = (...values) => delay(() => original(...values)); return writer; };
    return handle;
  };
  const sink = await store.createSink(), append = sink.append(new Blob(['owned'])); append.catch(() => {});
  const closing = sink.close().then(value => ({ value }), error => ({ error }));
  try {
    await reached; const abort = sink.abort();
    assert.equal(leases.size, 1, 'Outstanding I/O must retain its lease');
    if (late === 'resolve') release(); else fail(new Error('late I/O failure'));
    const outcome = await closing; await abort; await sink.abort();
    assert.equal(outcome.value, undefined); assert.ok(outcome.error); assert.equal(store.results.size, 0); assert.equal(store.sinks.size, 0); assert.equal(leases.size, 0); assert.equal(files.size, 0); assert.equal(removed, 1);
  } finally { release(); const outcome = await closing; await outcome.value?.dispose(); await store.dispose(); }
});
