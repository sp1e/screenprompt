import test from 'node:test';
import assert from 'node:assert/strict';
import { CaptureSession } from '../lib/capture.mjs';
const tick = () => new Promise(resolve => setTimeout(resolve, 0));
function source(kind = 'video') {
  const track = new EventTarget(), listeners = new Set();
  Object.assign(track, { kind, stopped: false, readyState: 'live', stop() { this.stopped = true; this.readyState = 'ended'; }, listeners });
  const add = track.addEventListener.bind(track), remove = track.removeEventListener.bind(track);
  track.addEventListener = (type, listener, options) => { if (type === 'ended') listeners.add(listener); add(type, listener, options); };
  track.removeEventListener = (type, listener, options) => { if (type === 'ended') listeners.delete(listener); remove(type, listener, options); };
  return { track, getTracks() { return [track]; }, getVideoTracks() { return kind === 'video' ? [track] : []; }, getAudioTracks() { return kind === 'audio' ? [track] : []; } };
}
test('cancel while chooser is pending resolves immediately and stops late display stream', async () => { let release; const displayPromise = new Promise(resolve => { release = resolve; }), session = new CaptureSession({}); const task = session.start({ displayPromise, microphone: false }); session.cancel(); await assert.rejects(task, { name: 'AbortError' }); const display = source(); release(display); await tick(); assert.equal(display.track.stopped, true); });
test('cancel while microphone is pending also stops the late microphone', async () => { const descriptor = Object.getOwnPropertyDescriptor(globalThis, 'navigator'); let release; const microphone = new Promise(resolve => { release = resolve; }); Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { mediaDevices: { getUserMedia: () => microphone } } }); try { const display = source(), session = new CaptureSession({}); let signalMic; const requested = new Promise(resolve => { signalMic = resolve; }); const task = session.start({ displayPromise: Promise.resolve(display), microphone: true, onState: state => { if (state === 'microphone') signalMic(); } }); await requested; session.cancel(); await assert.rejects(task, { name: 'AbortError' }); const mic = source('audio'); release(mic); await tick(); assert.equal(display.track.stopped, true); assert.equal(mic.track.stopped, true); } finally { if (descriptor) Object.defineProperty(globalThis, 'navigator', descriptor); else delete globalThis.navigator; } });
test('external display ended aborts pending microphone promptly and stops its late stream', { timeout: 2000 }, async () => {
  const descriptor = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
  let release, signalMic, deadline, sinks = 0;
  const microphone = new Promise(resolve => { release = resolve; }), requested = new Promise(resolve => { signalMic = resolve; });
  Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { mediaDevices: { getUserMedia: () => { signalMic(); return microphone; } } } });
  const display = source(), mic = source('audio'), session = new CaptureSession({ createSink() { sinks++; throw new Error('Capture must not start a sink after the display ends.'); } });
  const task = session.start({ displayPromise: Promise.resolve(display), microphone: true });
  try {
    await requested;
    display.track.stop(); display.track.dispatchEvent(new Event('ended'));
    await assert.rejects(Promise.race([task, new Promise((_, reject) => { deadline = setTimeout(() => reject(new Error('Display-ended did not abort the pending microphone within 200 ms.')), 200); })]), { name: 'AbortError' });
    assert.equal(display.track.stopped, true); assert.equal(session.state, 'idle');
    assert.equal(display.track.listeners.size, 0, 'The display-ended listener must be removed after abort.');
    release(mic); await tick();
    assert.equal(mic.track.stopped, true); assert.equal(sinks, 0);
  } finally {
    clearTimeout(deadline); session.cancel(); release(mic); await task.catch(() => {}); await tick();
    if (descriptor) Object.defineProperty(globalThis, 'navigator', descriptor); else delete globalThis.navigator;
  }
});
test('an already ended display aborts before requesting the microphone', async () => {
  const display = source(); display.track.stop();
  const session = new CaptureSession({});
  await assert.rejects(session.start({ displayPromise: Promise.resolve(display), microphone: false }), { name: 'AbortError' });
  assert.equal(display.track.listeners.size, 0);
});

function deferred() {
  let resolve, reject;
  const promise = new Promise((yes, no) => { resolve = yes; reject = no; });
  return { promise, resolve, reject };
}
async function within(promise, message) {
  let timer;
  try { return await Promise.race([promise, new Promise((_, reject) => { timer = setTimeout(() => reject(new Error(message)), 200); })]); }
  finally { clearTimeout(timer); }
}
function startupFixture(stage) {
  const names = ['document', 'MediaStream', 'AudioContext', 'MediaRecorder'];
  const descriptors = new Map(names.map(name => [name, Object.getOwnPropertyDescriptor(globalThis, name)]));
  const pending = deferred(), reached = deferred(), display = source(), desktopAudio = source('audio'), destination = source('audio');
  const tracks = [display.track, ...(stage === 'resume' ? [desktopAudio.track] : [])];
  display.getTracks = () => tracks;
  display.getAudioTracks = () => tracks.filter(track => track.kind === 'audio');
  const wait = value => { reached.resolve(); return pending.promise.then(() => value); };
  display.track.applyConstraints = () => stage === 'constraints' ? wait() : Promise.resolve();
  display.track.getSettings = () => ({ width: 640, height: 360, frameRate: 20 });
  const video = { muted: false, playsInline: false, srcObject: null, videoWidth: 640, videoHeight: 360, playing: false, pauses: 0,
    play() { const task = stage === 'play' ? wait() : Promise.resolve(); return task.then(() => { this.playing = true; }); },
    pause() { this.playing = false; this.pauses++; }, removeAttribute() {}, load() {} };
  const context = { closed: false, createMediaStreamDestination: () => ({ stream: destination }), createMediaStreamSource: () => ({ connect() {} }), resume: () => stage === 'resume' ? wait() : Promise.resolve(), close() { this.closed = true; return Promise.resolve(); } };
  const sink = { aborts: 0, abort() { this.aborts++; return Promise.reject(new Error('Late sink abort rejected.')); } };
  let recorderStarts = 0, sinkRequests = 0;
  class FakeStream {
    constructor(ownedTracks) { this.tracks = [...ownedTracks]; }
    getTracks() { return this.tracks; }
    getAudioTracks() { return this.tracks.filter(track => track.kind === 'audio'); }
    addTrack(track) { this.tracks.push(track); }
  }
  class FakeRecorder { static isTypeSupported() { return true; } start() { recorderStarts++; throw new Error('An aborted startup must not start a recorder.'); } }
  const globals = { document: { createElement(name) { assert.equal(name, 'video'); return video; } }, MediaStream: FakeStream, AudioContext: function () { return context; }, MediaRecorder: FakeRecorder };
  for (const name of names) Object.defineProperty(globalThis, name, { configurable: true, writable: true, value: globals[name] });
  const session = new CaptureSession({ createSink() { sinkRequests++; return stage === 'sink' ? wait(sink) : Promise.resolve(sink); } });
  return { pending, reached, display, destination, desktopAudio, video, context, sink, session,
    recorderStarts: () => recorderStarts, sinkRequests: () => sinkRequests,
    restore() { for (const [name, descriptor] of descriptors) { if (descriptor) Object.defineProperty(globalThis, name, descriptor); else delete globalThis[name]; } } };
}
for (const stage of ['constraints', 'play', 'resume', 'sink']) {
  for (const trigger of ['cancel', 'display-ended']) {
    for (const late of ['resolve', 'reject']) {
      test(`${trigger} aborts pending ${stage} before late ${late}`, { timeout: 2000 }, async () => {
        const fixture = startupFixture(stage), { session, display, pending } = fixture;
        const outcome = session.start({ displayPromise: Promise.resolve(display), microphone: false }).then(value => ({ value }), error => ({ error }));
        try {
          await within(fixture.reached.promise, `${stage} was not reached within 200 ms.`);
          if (trigger === 'cancel') session.cancel();
          else { display.track.stop(); display.track.dispatchEvent(new Event('ended')); }
          const result = await within(outcome, `${trigger} did not abort pending ${stage} within 200 ms before release.`);
          assert.equal(result.error?.name, 'AbortError');
          assert.equal(session.state, 'idle');
          assert.equal(display.track.stopped, true);
          assert.equal(display.track.listeners.size, 0, 'Abort must remove the display-ended listener before release.');
          if (stage === 'resume') {
            assert.equal(fixture.destination.track.stopped, true, 'The audio destination must be owned and stopped while resume is still pending.');
            assert.equal(fixture.desktopAudio.track.stopped, true);
            assert.equal(fixture.context.closed, true);
          }
          if (late === 'resolve') pending.resolve(); else pending.reject(new Error(`Late ${stage} rejected.`));
          await tick(); await tick();
          if (stage === 'play') { assert.equal(fixture.video.playing, false, 'A late play fulfillment must be paused again.'); assert.equal(fixture.video.srcObject, null); }
          if (stage === 'sink' && late === 'resolve') assert.equal(fixture.sink.aborts, 1, 'Abort a sink that arrives after cancellation, including a rejected abort.');
          assert.equal(fixture.recorderStarts(), 0);
          if (stage !== 'sink') assert.equal(fixture.sinkRequests(), 0);
        } finally {
          // Release the browser operation before awaiting startup, including on RED.
          pending.resolve(); session.cancel(); await outcome; await tick();
          fixture.restore();
        }
      });
    }
  }
}
test('markers only record while recording, use the recorder clock and stop at the limit', () => { const session = new CaptureSession({}); assert.equal(session.mark(), null); session.state = 'recording'; session.startedAt = performance.now() - 2500; const first = session.mark(); assert.ok(first >= 2.5 && first < 3.5, String(first)); for (let i = 1; i < 24; i++) assert.notEqual(session.mark(), null); assert.equal(session.markers.length, 24); assert.equal(session.mark(), null); assert.equal(session.markers.length, 24); session.state = 'processing'; assert.equal(session.mark(), null); });
for (const path of ['timer', 'recorder']) test(`the ${path} stops a recording two seconds before the five-minute limit`, async () => {
  const fixture = startupFixture('none'), { session } = fixture, interval = Object.getOwnPropertyDescriptor(globalThis, 'setInterval'), recorders = []; let fire;
  class Recorder extends EventTarget { static isTypeSupported() { return true; } state = 'inactive'; mimeType = 'video/webm'; constructor() { super(); recorders.push(this); } start() { this.state = 'recording'; } stop() { this.state = 'inactive'; queueMicrotask(() => this.dispatchEvent(new Event('stop'))); } }
  globalThis.MediaRecorder = Recorder; Object.assign(fixture.sink, { append: async () => {}, close: async () => ({ size: 1 }), abort: async () => {} });
  Object.defineProperty(globalThis, 'setInterval', { configurable: true, writable: true, value: action => { fire = action; return 1; } });
  try {
    const run = session.start({ displayPromise: Promise.resolve(fixture.display), microphone: false }); while (session.state !== 'recording' || !fire) await tick();
    const chunk = () => { if (path === 'timer') return fire(); const event = new Event('dataavailable'); event.data = new Blob(['x']); recorders[0].dispatchEvent(event); };
    session.startedAt = performance.now() - 297500; chunk(); assert.equal(recorders[0].state, 'recording');
    session.startedAt = performance.now() - 298100; chunk(); assert.equal(recorders[0].state, 'inactive'); await within(run, 'The recording did not finish.');
  } finally { session.cancel(); Object.defineProperty(globalThis, 'setInterval', interval); fixture.restore(); }
});
