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
