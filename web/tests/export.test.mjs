import test from 'node:test';
import assert from 'node:assert/strict';
import { runExport } from '../lib/export.mjs';

function deferred() { let resolve, reject; const promise = new Promise((yes, no) => { resolve = yes; reject = no; }); return { promise, resolve, reject }; }
const tick = () => new Promise(resolve => setTimeout(resolve, 0));
async function within(promise) { let timer; try { return await Promise.race([promise, new Promise((_, reject) => { timer = setTimeout(() => reject(new Error('Cancellation did not settle before release')), 200); })]); } finally { clearTimeout(timer); } }
function fixture(stage) {
  const descriptors = new Map(['document', 'AudioContext', 'MediaRecorder'].map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
  const reached = deferred(), pending = deferred(), controller = new AbortController();
  const hold = value => { reached.resolve(); return pending.promise.then(() => value); };
  const tracks = [], videoTrack = { stop() { this.stopped = true; } }, stream = { getTracks: () => tracks, getVideoTracks: () => [videoTrack], addTrack() {} };
  const video = new EventTarget(); Object.assign(video, { currentTime: 0, readyState: 2, playing: false, load() { if (this.src) queueMicrotask(() => this.dispatchEvent(new Event('loadeddata'))); }, removeAttribute() { this.src = ''; }, play() { this.playing = true; this.currentTime = 1; return stage === 'play' ? hold() : Promise.resolve(); }, pause() { this.playing = false; } });
  let captures = 0;
  const canvas = { getContext: () => ({ canvas, drawImage() {}, fillRect() {}, save() {}, restore() {} }), captureStream() { captures++; tracks.push(videoTrack); return stream; } };
  const audio = { closed: false, currentTime: 0, createGain: () => ({ gain: { setValueAtTime() {} }, connect() {} }), createMediaElementSource: () => ({ connect() {} }), createMediaStreamDestination() { const audioTrack = { stop() { this.stopped = true; } }; tracks.push(audioTrack); return { stream: { getTracks: () => [audioTrack], getAudioTracks: () => [audioTrack] } }; }, resume: () => stage === 'resume' ? hold() : Promise.resolve(), close() { this.closed = true; return Promise.resolve(); } };
  let starts = 0;
  class Recorder extends EventTarget {
    static isTypeSupported() { return true; }
    state = 'inactive';
    start() { starts++; this.state = 'recording'; }
    pause() { this.state = 'paused'; queueMicrotask(() => this.dispatchEvent(new Event('pause'))); }
    stop() { this.state = 'inactive'; queueMicrotask(() => { const event = new Event('dataavailable'); event.data = new Blob(['rendered']); this.dispatchEvent(event); this.dispatchEvent(new Event('stop')); }); }
  }
  const result = { size: 8, disposals: 0, async dispose() { this.disposals++; } };
  const sink = { aborts: 0, async append() {}, close: () => stage === 'close' ? hold(result) : Promise.resolve(result), async abort() { this.aborts++; } };
  const store = { createSink: () => stage === 'sink' ? hold(sink) : Promise.resolve(sink) };
  const globals = { document: { createElement: tag => tag === 'video' ? video : canvas }, AudioContext: function () { return audio; }, MediaRecorder: Recorder };
  for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
  return { reached, pending, controller, tracks, video, canvas, audio, result, sink, starts: () => starts, captures: () => captures,
    run: extra => runExport({ source: { url: 'blob:fixture', duration: 1, width: 640, height: 360 }, snapshot: { start: 0, end: 1, cuts: [], covers: [] }, store, signal: controller.signal, ...extra }),
    restore() { for (const [key, value] of descriptors) { if (value) Object.defineProperty(globalThis, key, value); else delete globalThis[key]; } }
  };
}
for (const stage of ['resume', 'sink', 'play', 'close']) for (const late of ['resolve', 'reject']) {
  test(`export cancels pending ${stage} before late ${late}`, { timeout: 2000 }, async () => {
    const f = fixture(stage), outcome = f.run().then(value => ({ value }), error => ({ error }));
    try {
      await within(f.reached.promise); f.controller.abort();
      const observed = await within(outcome); assert.equal(observed.error?.name, 'AbortError'); assert.equal(observed.value, undefined);
      assert.ok(f.tracks.every(track => track.stopped)); assert.equal(f.audio.closed, true); assert.equal(f.video.playing, false); assert.equal(f.canvas.width, 1);
      if (stage !== 'close') { assert.equal(f.starts(), 0); assert.equal(f.captures(), 0, 'No timestamped canvas frame before startup settles'); }
      if (late === 'resolve') f.pending.resolve(); else f.pending.reject(new Error('late rejection'));
      await tick(); await tick();
      assert.equal(f.result.disposals, stage === 'close' && late === 'resolve' ? 1 : 0);
      if (stage === 'sink' && late === 'resolve') assert.equal(f.sink.aborts, 1);
    } finally { f.controller.abort(); f.pending.resolve(); await outcome; await tick(); f.restore(); }
  });
}
test('already cancelled export does not start recording or allocate a sink', async () => {
  const f = fixture('none'); try { f.controller.abort(); await assert.rejects(f.run(), { name: 'AbortError' }); assert.equal(f.starts(), 0); assert.equal(f.sink.aborts, 0); } finally { f.restore(); }
});
test('abort from final progress cannot publish the completed result', async () => {
  const f = fixture('none'); let completed = 0;
  try { await assert.rejects(f.run({ onProgress(value) { if (value === 1 && ++completed === 2) f.controller.abort(); } }), { name: 'AbortError' }); assert.equal(f.result.disposals, 1); } finally { f.restore(); }
});
