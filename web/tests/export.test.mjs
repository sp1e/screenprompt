import test from 'node:test';
import assert from 'node:assert/strict';
import { runExport } from '../lib/export.mjs';

function deferred() { let resolve, reject; const promise = new Promise((yes, no) => { resolve = yes; reject = no; }); return { promise, resolve, reject }; }
const tick = () => new Promise(resolve => setTimeout(resolve, 0));
async function within(promise) { let timer; try { return await Promise.race([promise, new Promise((_, reject) => { timer = setTimeout(() => reject(new Error('Cancellation did not settle before release')), 200); })]); } finally { clearTimeout(timer); } }
// playback moves the video clock forward by pace per timer tick, or jumps straight to jump. lag is how far the picture trails the clock while playing.
function fixture(stage, { jump, lag = 0, pace = .2 } = {}) {
  const descriptors = new Map(['document', 'AudioContext', 'MediaRecorder', 'VideoFrame'].map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
  const reached = deferred(), pending = deferred(), controller = new AbortController();
  const hold = value => { reached.resolve(); return pending.promise.then(() => value); };
  const tracks = [], videoTrack = { stop() { this.stopped = true; } }, stream = { getTracks: () => tracks, getVideoTracks: () => [videoTrack], addTrack() {} };
  const video = new EventTarget(); Object.assign(video, { currentTime: 0, readyState: 2, playing: false, load() { if (this.src) queueMicrotask(() => this.dispatchEvent(new Event('loadeddata'))); }, removeAttribute() { this.src = ''; }, play() { this.playing = true; if (jump) this.currentTime = jump; const step = () => { if (!this.playing) return; this.currentTime = Math.min(1, this.currentTime + pace); this.timer = setTimeout(step, 5); }; clearTimeout(this.timer); this.timer = setTimeout(step, 5); return stage === 'play' ? hold() : Promise.resolve(); }, pause() { this.playing = false; clearTimeout(this.timer); } });
  const pictures = [], levels = []; let sought = 0; Object.defineProperty(video, 'currentTime', { get: () => sought, set(value) { sought = value; if (!this.playing) queueMicrotask(() => this.dispatchEvent(new Event('seeked'))); } });
  let captures = 0;
  const canvas = { getContext: () => ({ canvas, drawImage(image) { if (image !== canvas) pictures.push({ time: (image === video ? new Picture() : image).timestamp / 1e6, covered: false }); }, fillRect() { pictures.at(-1).covered = true; }, save() {}, restore() {} }), captureStream() { captures++; tracks.push(videoTrack); return stream; } };
  const audio = { closed: false, currentTime: 0, createGain: () => ({ gain: { cancelScheduledValues() {}, setValueAtTime(value, at) { levels.push({ value, at, video: video.currentTime }); } }, connect() {} }), createMediaElementSource: () => ({ connect() {} }), createMediaStreamDestination() { const audioTrack = { stop() { this.stopped = true; } }; tracks.push(audioTrack); return { stream: { getTracks: () => [audioTrack], getAudioTracks: () => [audioTrack] } }; }, resume: () => stage === 'resume' ? hold() : Promise.resolve(), close() { this.closed = true; return Promise.resolve(); } };
  let starts = 0;
  class Recorder extends EventTarget {
    static isTypeSupported() { return true; }
    state = 'inactive';
    start() { starts++; this.state = 'recording'; }
    pause() { this.state = 'paused'; queueMicrotask(() => this.dispatchEvent(new Event('pause'))); }
    resume() { this.state = 'recording'; queueMicrotask(() => this.dispatchEvent(new Event('resume'))); }
    stop() { this.state = 'inactive'; queueMicrotask(() => { const event = new Event('dataavailable'); event.data = new Blob(['rendered']); this.dispatchEvent(event); this.dispatchEvent(new Event('stop')); }); }
  }
  const result = { size: 8, disposals: 0, async dispose() { this.disposals++; } };
  const sink = { aborts: 0, async append() {}, close: () => stage === 'close' ? hold(result) : Promise.resolve(result), async abort() { this.aborts++; } };
  const store = { createSink: () => stage === 'sink' ? hold(sink) : Promise.resolve(sink) };
  const page = Object.assign(new EventTarget(), { hidden: false, createElement: tag => tag === 'video' ? video : canvas });
  class Picture { constructor() { this.timestamp = Math.round((video.playing ? Math.max(0, video.currentTime - lag) : video.currentTime) * 1e6); this.displayWidth = 640; this.displayHeight = 360; } close() {} }
  const globals = { document: page, VideoFrame: Picture, AudioContext: function () { return audio; }, MediaRecorder: Recorder };
  for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
  return { reached, pending, controller, tracks, video, canvas, audio, result, sink, page, pictures, levels, starts: () => starts, captures: () => captures,
    run: ({ edits, ...extra } = {}) => runExport({ source: { url: 'blob:fixture', duration: 1, width: 640, height: 360 }, snapshot: { start: 0, end: 1, cuts: [], covers: [], ...edits }, store, signal: controller.signal, ...extra }),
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
test('a kept interval that playback has already passed is a silent still from its first picture', async () => {
  const f = fixture('none', { jump: .5 });
  try { await f.run({ edits: { end: .2 } }); assert.ok(f.pictures.length > 0); assert.deepEqual(f.pictures.filter(p => p.time >= .2), [], 'No picture from the removed part'); assert.ok(f.levels.every(l => l.value === 0), 'The sound never opens'); }
  finally { f.restore(); }
});
test('a longer kept interval that playback has already passed stops the export with a clear error', async () => {
  const f = fixture('none', { jump: .8 });
  try { await assert.rejects(f.run({ edits: { end: .5 } }), /hann inte med ett behållet avsnitt/); assert.equal(f.sink.aborts, 1); assert.deepEqual(f.pictures.filter(p => p.time >= .5), []); assert.ok(f.levels.every(l => l.value === 0)); }
  finally { f.restore(); }
});
test('silence is scheduled for the end of the kept interval as soon as the sound opens', async () => {
  const f = fixture('none', { pace: .02 });
  try {
    await f.run({ edits: { end: .5 } }); const opened = f.levels.flatMap((l, i) => l.value === 1 ? [[l, f.levels[i + 1]]] : []); assert.ok(opened.length > 0);
    for (const [open, close] of opened) { assert.deepEqual([close?.value, close?.video], [0, open.video], 'The silence is booked in the same step'); assert.ok(open.video + close.at - open.at < .5, `Sound may run to ${open.video + close.at - open.at}`); }
  } finally { f.restore(); }
});
test('a picture that trails the clock keeps its cover until it has left the covered time', async () => {
  const f = fixture('none', { lag: .1, pace: .02 });
  try {
    await f.run({ edits: { covers: [{ start: .2, end: .5, x: 0, y: 0, width: 1, height: 1 }] } });
    const inside = f.pictures.filter(p => p.time >= .2 && p.time < .5); assert.ok(inside.length > 2); assert.ok(inside.every(p => p.covered), JSON.stringify(inside)); assert.ok(f.pictures.some(p => p.time > .5 && !p.covered), 'The cover ends');
  } finally { f.restore(); }
});
test('an export in a hidden tab pauses, tells why and continues from the same place', async () => {
  const f = fixture('none', { pace: .02 }), told = [], hide = hidden => { f.page.hidden = hidden; f.page.dispatchEvent(new Event('visibilitychange')); };
  try {
    const run = f.run({ onHidden: value => told.push(value) }); while (f.video.currentTime < .4) await tick(); hide(true); await tick(); await tick();
    const stopped = f.video.currentTime, drawn = f.pictures.length; assert.equal(f.video.playing, false); await new Promise(resolve => setTimeout(resolve, 80)); assert.equal(f.video.currentTime, stopped); assert.equal(f.pictures.length, drawn, 'A hidden tab exports nothing'); assert.deepEqual(told, [true]);
    hide(false); assert.equal(await run, f.result); assert.deepEqual(told, [true, false]); assert.equal(f.starts(), 1); assert.ok(f.pictures.slice(drawn).every(p => p.time >= stopped - 1e-6), 'Nothing is exported twice');
  } finally { f.controller.abort(); f.restore(); }
});
test('the end of a cover is measured only while the tab is shown', async () => {
  const f = fixture('none', { pace: .02 }); let measured = 0; const seen = f.video.dispatchEvent.bind(f.video);
  // The tab is hidden before the first measurement and again during it: a hidden tab can hand out an older picture.
  f.video.dispatchEvent = event => { if (event.type === 'seeked' && f.video.currentTime === .5 && ++measured === 1) { f.page.hidden = true; setTimeout(() => { f.page.hidden = false; f.page.dispatchEvent(new Event('visibilitychange')); }, 20); } return seen(event); };
  try {
    f.page.hidden = true; const run = f.run({ edits: { covers: [{ start: .2, end: .5, x: 0, y: 0, width: 1, height: 1 }] } }); await new Promise(resolve => setTimeout(resolve, 30)); assert.equal(measured, 0, 'Nothing is measured in a hidden tab');
    f.page.hidden = false; f.page.dispatchEvent(new Event('visibilitychange')); await run; assert.equal(measured, 2, 'A measurement in a hidden tab is made again');
  } finally { f.controller.abort(); f.restore(); }
});
test('a playback start that the browser refuses in a hidden tab waits for the tab', async () => {
  const f = fixture('none', { pace: .02 }), play = f.video.play; let refused = 0;
  f.video.play = function () { if (refused++) return play.call(this); f.page.hidden = true; setTimeout(() => { f.page.hidden = false; f.page.dispatchEvent(new Event('visibilitychange')); }, 20); return Promise.reject(new DOMException('Paused to save power', 'AbortError')); };
  try { assert.equal(await f.run(), f.result); assert.equal(f.starts(), 1); assert.equal(refused, 2); } finally { f.controller.abort(); f.restore(); }
});
test('a refused playback start in a shown tab still ends the export', async () => {
  const f = fixture('none'); f.video.play = () => Promise.reject(new DOMException('Not allowed', 'NotAllowedError'));
  try { await assert.rejects(f.run(), { name: 'NotAllowedError' }); assert.equal(f.starts(), 0); } finally { f.restore(); }
});
test('a hidden export can be cancelled', async () => {
  const f = fixture('none');
  try { f.page.hidden = true; const run = f.run(); await tick(); f.controller.abort(); await assert.rejects(within(run), { name: 'AbortError' }); assert.equal(f.starts(), 0); } finally { f.restore(); }
});
