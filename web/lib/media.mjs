import { LIMITS } from './domain.mjs';
export const stopTracks = stream => stream?.getTracks().forEach(track => track.stop());
export function checkAbort(signal) { if (signal?.aborted) throw new DOMException('Avbruten', 'AbortError'); }
// Abort releases the caller promptly. The underlying operation still settles;
// its late value keeps an explicit owner until disposal has completed.
export function abortable(signal, operation, releaseLate = () => {}) {
  return new Promise((resolve, reject) => {
    let settled = false;
    const abort = () => { if (settled) return; settled = true; signal?.removeEventListener('abort', abort); reject(new DOMException('Avbruten', 'AbortError')); };
    signal?.addEventListener('abort', abort, { once: true });
    if (signal?.aborted) { abort(); return; }
    let task;
    try { task = operation(); } catch (error) { task = Promise.reject(error); }
    Promise.resolve(task).then(value => {
      if (settled || signal?.aborted) { abort(); Promise.resolve().then(() => releaseLate(value)).catch(() => {}); return; }
      settled = true; signal?.removeEventListener('abort', abort); resolve(value);
    }, error => { if (settled) return; settled = true; signal?.removeEventListener('abort', abort); reject(error); });
  });
}
export function chooseMime(Recorder = globalThis.MediaRecorder) { if (!Recorder) throw new Error('Den här webbläsaren saknar MediaRecorder. Importera eller använd en nyare Chrome/Edge.'); for (const type of ['video/webm;codecs=vp8,opus', 'video/webm;codecs=vp8', 'video/webm', 'video/mp4']) if (Recorder.isTypeSupported(type)) return type; throw new Error('Webbläsaren saknar ett inspelningsformat som stöds.'); }
export const extensionFor = type => type.includes('mp4') ? 'mp4' : 'webm';
export function waitEvent(target, event, { signal, timeout = 10000 } = {}) { return new Promise((resolve, reject) => { const timer = setTimeout(() => done(new Error('Mediet svarade inte inom tidsgränsen.')), timeout); const good = () => done(); const bad = () => done(new Error('Webbläsaren kunde inte avkoda videon.')); const aborted = () => done(new DOMException('Avbruten', 'AbortError')); function done(error) { clearTimeout(timer); target.removeEventListener(event, good); target.removeEventListener('error', bad); signal?.removeEventListener('abort', aborted); error ? reject(error) : resolve(); } target.addEventListener(event, good, { once: true }); target.addEventListener('error', bad, { once: true }); signal?.addEventListener('abort', aborted, { once: true }); if (signal?.aborted) aborted(); }); }
// exact seeks even to the current time: after playback the picture on hand can belong to another moment than the clock.
export async function seekVideo(video, time, signal, exact = false) { if (signal?.aborted) throw new DOMException('Avbruten', 'AbortError'); if (!exact && !video.seeking && Math.abs(video.currentTime - time) < 0.0001 && video.readyState >= 2) return; const ready = waitEvent(video, 'seeked', { signal }); video.currentTime = time; await ready; }
export async function loadVideo(video, url, signal) { const loaded = waitEvent(video, 'loadeddata', { signal }); video.src = url; video.load(); await loaded; }
export function releaseVideo(video) { video.pause(); video.srcObject = null; video.removeAttribute('src'); video.load(); }
// Browsers run a hidden tab's timers once a second, but a worker keeps its pace. This module is its own worker script, so the page
// policy and the published files stay the same. The page timer runs until the worker has answered, and goes on if it never does.
export function steadyInterval(action, ms) {
  let timer = setInterval(action, ms), worker, stopped = false;
  if (typeof Worker !== 'undefined') {
    try { worker = new Worker(import.meta.url, { type: 'module' }); worker.addEventListener('message', () => { if (stopped) return; clearInterval(timer); action(); }); worker.postMessage(ms); } catch (error) { console.warn('Tidtagningen kör i sidan, utan bakgrundstråd.', error); }
  }
  return () => { stopped = true; clearInterval(timer); worker?.terminate(); };
}
if (typeof WorkerGlobalScope !== 'undefined' && globalThis instanceof WorkerGlobalScope) globalThis.addEventListener('message', event => { setInterval(() => globalThis.postMessage(null), event.data); });
// The app's own recordings and exports pass seconds: Infinity. A finished file is never refused for its length.
export async function validateMediaBlob(blob, { signal, seconds = LIMITS.seconds } = {}) {
  if (!blob?.size || blob.size > LIMITS.fileBytes) throw new Error('Välj en videofil som är högst 128 MiB.');
  const url = URL.createObjectURL(blob), video = document.createElement('video'); video.preload = 'auto'; video.muted = true;
  try {
    await loadVideo(video, url, signal);
    if (!Number.isFinite(video.duration)) { await seekVideo(video, Math.min(seconds, 86400) + 1, signal); }
    const duration = video.duration;
    if (!Number.isFinite(duration) || duration <= 0 || duration > seconds) throw new Error(seconds === Infinity ? 'Videofilen gick inte att avkoda.' : 'Videon måste vara avkodningsbar och högst fem minuter.');
    if (!video.videoWidth || !video.videoHeight || video.videoWidth > LIMITS.width || video.videoHeight > LIMITS.height) throw new Error('Videon får vara högst 3840 × 2160 bildpunkter.');
    await seekVideo(video, Math.min(duration / 2, 0.1), signal);
    if (video.getVideoPlaybackQuality && video.getVideoPlaybackQuality().totalVideoFrames < 1) throw new Error('Videofilen innehåller ingen avkodad bildruta. Exportera på nytt eller välj en annan fil.');
    const probe = document.createElement('canvas'); probe.width = 2; probe.height = 2; probe.getContext('2d').drawImage(video, 0, 0, 2, 2); probe.getContext('2d').getImageData(0, 0, 1, 1);
    return { duration, width: video.videoWidth, height: video.videoHeight, type: blob.type || 'video/webm', size: blob.size };
  } finally { releaseVideo(video); URL.revokeObjectURL(url); }
}
