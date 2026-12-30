import { cropSize, renderFrame, validateEdits } from './domain.mjs';
import { abortable, chooseMime, loadVideo, releaseVideo, seekVideo, stopTracks, waitEvent } from './media.mjs';
// The clock of a playing video and the picture it hands out differ by up to 0,2 s in both directions, so masks and cuts follow the
// timestamp of the picture itself. Without VideoFrame (older browsers) covers and cuts get a wider margin instead.
const pictures = () => typeof VideoFrame !== 'undefined';
function currentPicture(video) { if (!pictures()) return null; try { return new VideoFrame(video); } catch { return null; } }
function pictureTime(video) { const picture = currentPicture(video), time = picture ? picture.timestamp / 1e6 : null; picture?.close(); return time; }
function visible(signal) {
  return new Promise((resolve, reject) => {
    const settle = () => { if (document.hidden && !signal?.aborted) return; document.removeEventListener('visibilitychange', settle); signal?.removeEventListener('abort', settle); signal?.aborted ? reject(new DOMException('Exporten avbröts.', 'AbortError')) : resolve(); };
    document.addEventListener('visibilitychange', settle); signal?.addEventListener('abort', settle); settle();
  });
}
export async function runExport({ source, snapshot, store, signal, onProgress = () => {}, onHidden = () => {} }) {
  const edits = validateEdits(source.duration, snapshot), duration = edits.ranges.reduce((n, r) => n + r.end - r.start, 0);
  const video = document.createElement('video'); video.playsInline = true; video.preload = 'auto';
  const canvas = document.createElement('canvas'); Object.assign(canvas, cropSize(source, edits.crop)); const ctx = canvas.getContext('2d', { alpha: false });
  let stream, audioStream, audioContext, gain, recorder, sink, failure, result, guard, frameTimer, ended, finishActive, recorderStarted = false, stopped = false;
  const check = () => { if (signal?.aborted) throw new DOMException('Exporten avbröts.', 'AbortError'); if (failure) throw failure; };
  const startPlayback = () => abortable(signal, () => video.play(), () => releaseVideo(video));
  const stopRecorder = () => { if (recorder && recorder.state !== 'inactive') { try { recorder.stop(); } catch {} } };
  const cancel = () => { gain?.gain.cancelScheduledValues(audioContext.currentTime); gain?.gain.setValueAtTime(0, audioContext.currentTime); video.pause(); finishActive?.(failure ?? new DOMException('Exporten avbröts.', 'AbortError')); stopRecorder(); };
  signal?.addEventListener('abort', cancel, { once: true });
  try {
    check(); await loadVideo(video, source.url, signal); check();
    // Recorder receives only the rendered canvas and this isolated audio route.
    // The audio destination is deliberately never connected to speakers.
    // A picture from outside the kept interval is never drawn; the canvas then keeps the last picture that was.
    const margin = pictures() ? .065 : .25;
    let pictured = false;
    const drawPicture = (range, boundary, first) => {
      const time = video.currentTime, picture = currentPicture(video); if (picture) pictured = true;
      try {
        if (time >= boundary || (pictures() && !picture)) return; const shown = picture ? picture.timestamp / 1e6 : time;
        if (shown < first || shown > range.end - .001) return; renderFrame(ctx, picture ?? video, time, edits.covers, edits.crop, shown); return true;
      } finally { picture?.close(); }
    };
    // Silence is scheduled ahead in the audio graph, so a busy page cannot let removed sound through before its next check.
    const openAudio = boundary => { if (!gain) return; const now = audioContext.currentTime, left = boundary - video.currentTime; gain.gain.cancelScheduledValues(now); gain.gain.setValueAtTime(left > 0 ? 1 : 0, now); gain.gain.setValueAtTime(0, now + Math.max(0, left)); };
    const closeAudio = () => { if (!gain) return; gain.gain.cancelScheduledValues(audioContext.currentTime); gain.gain.setValueAtTime(0, audioContext.currentTime); };
    if (snapshot.audio !== false) { audioContext = new AudioContext(); gain = audioContext.createGain(); gain.gain.value = 0; const destination = audioContext.createMediaStreamDestination(); audioStream = destination.stream; audioContext.createMediaElementSource(video).connect(gain); gain.connect(destination); await abortable(signal, () => audioContext.resume()); } else video.muted = true;
    const mimeType = chooseMime(); sink = await abortable(signal, () => store.createSink({ type: mimeType, onError: error => { failure = error; cancel(); } }), late => late.abort()); check();
    // A hidden tab gets one timer a second and Chromium can stop decoding the picture, so the export waits until the tab is shown.
    const untilVisible = async () => { if (!document.hidden) return false; onHidden(true); await visible(signal); onHidden(false); return true; };
    // A cover that ends inside a kept interval stays until the picture that is due at its end time has arrived.
    for (const cover of edits.covers) { if (!pictures()) { cover.start -= margin; cover.end += margin; continue; } if (!edits.ranges.some(r => cover.end > r.start && cover.end < r.end)) continue; do { await untilVisible(); await seekVideo(video, cover.end, signal, true); check(); } while (document.hidden); cover.release = pictureTime(video) ?? cover.end; }
    let completed = 0, interrupted = false; const queue = [...edits.ranges];
    while (queue.length) {
      const range = queue[0], boundary = Math.max(range.start, range.end - margin), brief = range.end - range.start < margin + .19;
      check(); video.pause(); closeAudio(); pictured = false;
      if (recorder?.state === 'recording') { const paused = waitEvent(recorder, 'pause', { signal }); recorder.pause(); await paused; }
      if (await untilVisible()) interrupted = true;
      await seekVideo(video, range.start, signal, interrupted); check(); renderFrame(ctx, video, range.start, edits.covers, edits.crop);
      const first = pictureTime(video) ?? (range.start > 0 ? range.start : -Infinity);
      // Decoder startup can be delayed. Keep the recorder inactive/paused and
      // audio silent until playback has actually started for this interval.
      // A muted video can also be refused when the tab is hidden at this moment.
      try { await startPlayback(); } catch (error) { if (signal?.aborted || !document.hidden) throw error; }
      check(); if (document.hidden) continue;
      if (!recorder) {
        // captureStream queues an initial canvas frame. Create it only after
        // seek/play/cache startup, otherwise that old frame predates audio and
        // stretches the muxed timeline by the entire startup delay.
        drawPicture(range, boundary, first);
        stream = canvas.captureStream(20);
        audioStream?.getAudioTracks().forEach(track => stream.addTrack(track));
        recorder = new MediaRecorder(stream, { mimeType, videoBitsPerSecond: 2_000_000, audioBitsPerSecond: 96_000 });
        ended = new Promise((resolve, reject) => { recorder.addEventListener('stop', () => { stopped = true; resolve(); }, { once: true }); recorder.addEventListener('error', event => { failure = event.error ?? new Error('Videokodningen misslyckades.'); cancel(); reject(failure); }, { once: true }); }); ended.catch(() => {});
        recorder.addEventListener('dataavailable', event => { if (event.data.size && !signal?.aborted) sink.append(event.data).catch(error => { failure = error; cancel(); }); });
      }
      if (recorder.state === 'inactive') { recorder.start(250); recorderStarted = true; } else { const resumed = waitEvent(recorder, 'resume', { signal }); recorder.resume(); await resumed; }
      // The recorder needs a changed canvas for every frame, so a picture that is held is painted over itself.
      const emitFrame = () => { if (!drawPicture(range, boundary, first)) ctx.drawImage(canvas, 0, 0); stream.getVideoTracks()[0].requestFrame?.(); };
      const stoppedAt = await new Promise((resolve, reject) => {
        let done = false;
        const finish = error => { if (done) return; done = true; finishActive = undefined; const at = video.currentTime; clearTimeout(guard); clearTimeout(frameTimer); video.pause(); closeAudio(); if (recorder.state === 'recording') recorder.pause(); signal?.removeEventListener('abort', abort); document.removeEventListener('visibilitychange', hide); error ? reject(error) : resolve(at); }; finishActive = finish;
        const hide = () => { if (document.hidden) finish(failure); }; document.addEventListener('visibilitychange', hide);
        const abort = () => finish(new DOMException('Exporten avbröts.', 'AbortError'));
        signal?.addEventListener('abort', abort, { once: true });
        if (document.hidden) return finish(failure);
        // The boundary ends before the next decoded frame/audio boundary. This small
        // codec guard avoids leaking queued audio from a removed interval.
        emitFrame();
        // The boundary cuts most of a very short interval, and playback can pass it before the recorder runs.
        // Its last allowed picture then stays, without sound, until the interval has got its length.
        const until = performance.now() + (range.end - range.start) * 1000;
        const end = () => { clearTimeout(guard); clearTimeout(frameTimer); if (!brief || performance.now() >= until) return finish(failure); video.pause(); closeAudio(); emitFrame(); frameTimer = setTimeout(end, Math.max(1, Math.min(40, until - performance.now()))); };
        if (video.currentTime >= boundary) { if (brief) end(); else finish(new Error('Exporten hann inte med ett behållet avsnitt. Prova igen; källan finns kvar.')); return; }
        openAudio(boundary);
        // Detached videos can stop receiving presentation callbacks. An export
        // clock requests at most one rendered frame per 50ms, including the first
        // frame after recorder start/resume, without depending on page painting.
        const draw = () => { if (done) return; try { check(); const time = video.currentTime; if (time >= boundary || video.ended || recorder.state === 'inactive') return end(); openAudio(boundary); emitFrame(); onProgress(Math.min(1, (completed + time - range.start) / duration)); frameTimer = setTimeout(draw, 50); } catch (error) { finish(error); } };
        frameTimer = setTimeout(draw, 50);
        // Follow decoded media time, rather than treating a wall-clock deadline
        // as proof of completion. A busy decoder can advance more slowly.
        let lastTime = video.currentTime, lastProgress = performance.now();
        const watchProgress = () => {
          if (done) return;
          const time = video.currentTime;
          if (time >= boundary || video.ended) return end();
          // Chromium can pause a detached video without any script call; restart it.
          if (video.paused && !video.ended) video.play().catch(() => {}); if (time > lastTime + .005) { lastTime = time; lastProgress = performance.now(); }
          if (performance.now() - lastProgress > 10000) return finish(new Error('Videons uppspelning stannade under exporten. Prova igen; källan finns kvar.'));
          guard = setTimeout(watchProgress, Math.max(10, Math.min(250, (boundary - time) * 1000)));
        };
        guard = setTimeout(watchProgress, Math.max(10, Math.min(250, (boundary - video.currentTime) * 1000)));
        if (signal?.aborted) abort();
      });
      if (pictures() && !pictured && !brief && stoppedAt >= boundary) throw new Error('Webbläsaren kunde inte läsa videons bilder under exporten. Prova igen; källan finns kvar.');
      if (document.hidden && stoppedAt < boundary) { const at = Math.max(range.start, stoppedAt); completed += at - range.start; queue[0] = { start: at, end: range.end }; continue; }
      queue.shift(); interrupted = false; completed += range.end - range.start; onProgress(Math.min(1, completed / duration));
    }
    check(); stopRecorder(); await ended; check(); result = await abortable(signal, () => sink.close(), late => late.dispose()); check(); if (!result.size) throw new Error('Exporten blev tom. Originalet har inte använts som reserv.'); onProgress(1); check(); return result;
  } catch (error) { stopRecorder(); if (recorderStarted && !stopped) await ended.catch(() => {}); const cleanup = result ? result.dispose() : sink?.abort(); if (signal?.aborted) Promise.resolve(cleanup).catch(() => {}); else await cleanup; throw error; }
  finally { signal?.removeEventListener('abort', cancel); clearTimeout(guard); clearTimeout(frameTimer); stopTracks(stream); stopTracks(audioStream); releaseVideo(video); if (audioContext) await audioContext.close().catch(() => {}); canvas.width = 1; canvas.height = 1; }
}
