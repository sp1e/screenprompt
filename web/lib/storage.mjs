import { LIMITS } from './domain.mjs';
export const CACHE_NAME = 'screenprompt-temporary-v1';
export const FILE_PREFIX = 'sp-v1-';
export const lockName = name => `${CACHE_NAME}:${name}`;
const id = () => globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(16).slice(2)}`;
export class TemporaryStore {
  constructor({ navigator: nav = globalThis.navigator, ramLimit = LIMITS.ramBytes, fileLimit = LIMITS.fileBytes, pendingLimit = LIMITS.pendingBytes } = {}) { this.nav = nav; this.ramLimit = ramLimit; this.fileLimit = fileLimit; this.pendingLimit = pendingLimit; this.ramBytes = 0; this.sinks = new Set(); this.results = new Set(); this.mode = 'RAM'; }
  async init() {
    if (this.nav?.storage?.getDirectory && this.nav?.locks?.request) {
      try { const root = await this.nav.storage.getDirectory(); this.dir = await root.getDirectoryHandle(CACHE_NAME, { create: true }); const probe = `${FILE_PREFIX}${Date.now()}-${id()}.probe`; const h = await this.dir.getFileHandle(probe, { create: true }); const w = await h.createWritable(); await w.close(); await this.dir.removeEntry(probe); this.mode = 'OPFS'; await this.cleanup(); } catch { this.dir = null; }
    }
    return this;
  }
  async cleanup({ maxAge = 7 * 86400000, softBytes = 256 * 1024 ** 2, now = Date.now() } = {}) {
    if (!this.dir) return;
    const files = [];
    for await (const [name, handle] of this.dir.entries()) { if (!name.startsWith(FILE_PREFIX) || handle.kind !== 'file') continue; try { const file = await handle.getFile(); files.push({ name, size: file.size, time: file.lastModified }); } catch {} }
    files.sort((a, b) => a.time - b.time); let total = files.reduce((n, f) => n + f.size, 0);
    for (const f of files) { if (now - f.time <= maxAge && total <= softBytes) continue; await this.nav.locks.request(lockName(f.name), { ifAvailable: true, mode: 'exclusive' }, async lock => { if (lock) { try { await this.dir.removeEntry(f.name); total -= f.size; } catch {} } }); }
  }
  async createSink({ type = 'video/webm', onError = () => {} } = {}) {
    let handle, writer, releaseLock, lockTask, name;
    if (this.dir) {
      name = `${FILE_PREFIX}${Date.now()}-${id()}.media`;
      const acquired = new Promise((resolve, reject) => {
        lockTask = this.nav.locks.request(lockName(name), { mode: 'exclusive' }, async () => {
          const held = new Promise(resolveHeld => { releaseLock = resolveHeld; });
          try { handle = await this.dir.getFileHandle(name, { create: true }); writer = await handle.createWritable(); resolve(); await held; } catch (error) { try { await writer?.abort(); } catch {} try { await this.dir.removeEntry(name); } catch {} releaseLock?.(); reject(error); }
        });
        lockTask.catch(reject);
      });
      await acquired;
    }
    const store = this; let bytes = 0, pending = 0, chain = Promise.resolve(), state = 'open', failure = null, chunks = [], closeTask, abortTask, cleanupTask;
    const fail = error => { if (!failure) { failure = error instanceof Error ? error : new Error(String(error)); onError(failure); } return failure; };
    const checkOpen = () => { if (state === 'aborted') throw new DOMException('Avbruten', 'AbortError'); if (failure) throw failure; };
    const cleanup = () => cleanupTask ??= (async () => {
      // Keep the lease until all queued writes and terminal I/O have settled.
      await chain;
      if (writer) { try { await writer.abort(); } catch {} try { await store.dir.removeEntry(name); } catch {} releaseLock?.(); await lockTask; }
      else store.ramBytes -= bytes;
      chunks = []; store.sinks.delete(sink);
    })();
    const sink = {
      get bytes() { return bytes; }, get pending() { return pending; }, get state() { return state; }, name,
      append(blob) {
        if (state !== 'open' || failure) return Promise.reject(failure ?? new Error('Inspelningen är avslutad.'));
        if (!blob?.size) return Promise.resolve();
        if (bytes + blob.size > store.fileLimit || pending + blob.size > store.pendingLimit || (!writer && store.ramBytes + blob.size > store.ramLimit)) return Promise.reject(fail(new Error('Lagringsgränsen nåddes. Jobbet avbröts; den ofärdiga filen kastas.')));
        bytes += blob.size; pending += blob.size; if (!writer) store.ramBytes += blob.size;
        const operation = chain.then(async () => { if (failure || state === 'aborted') throw failure ?? new Error('Avbruten.'); if (writer) await writer.write(blob); else chunks.push(blob); }).catch(error => { throw fail(error); }).finally(() => { pending -= blob.size; });
        chain = operation.catch(() => {}); return operation;
      },
      close() {
        if (state !== 'open') return Promise.reject(new Error('Filen är redan avslutad.')); state = 'closing';
        closeTask = (async () => {
          try {
            await chain; checkOpen();
            if (writer) { await writer.close(); checkOpen(); }
            let blob = writer ? await handle.getFile() : new Blob(chunks, { type }); checkOpen();
            state = 'closed'; store.sinks.delete(sink); chunks = [];
            let disposal;
            const result = { type, size: blob.size, name, mode: writer ? 'OPFS' : 'RAM', async blob() { if (!blob) throw new Error('Filen har frigjorts.'); return blob; }, dispose() { return disposal ??= (async () => { blob = null; store.results.delete(result); await cleanup(); })(); } };
            store.results.add(result); return result;
          } catch (error) { if (error.name !== 'AbortError') fail(error); state = 'aborted'; await cleanup(); throw error; }
        })();
        return closeTask;
      },
      abort() {
        if (state === 'closed') return Promise.resolve();
        state = 'aborted';
        return abortTask ??= (async () => { await closeTask?.catch(() => {}); await cleanup(); })();
      }
    };
    this.sinks.add(sink); return sink;
  }
  async dispose() { await Promise.allSettled([...this.sinks].map(s => s.abort())); await Promise.allSettled([...this.results].map(r => r.dispose())); }
}
