import { cropSize, renderFrame, validateEdits } from './domain.mjs';
import { abortable, chooseMime, loadVideo, releaseVideo, seekVideo, stopTracks, waitEvent } from './media.mjs';
export async function runExport({ source, snapshot, store, signal, onProgress = () => {} }) {
  const edits = validateEdits(source.duration, snapshot), duration = edits.ranges.reduce((n, r) => n + r.end - r.start, 0);
  const video = document.createElement('video'); video.playsInline = true; video.preload = 'auto';
  const canvas = document.createElement('canvas'); Object.assign(canvas, cropSize(source, edits.crop)); const ctx = canvas.getContext('2d', { alpha: false });
  let stream, audioStream, audioContext, gain, recorder, sink, failure, result, frameId, guard, frameTimer, ended, finishActive, recorderStarted = false, stopped = false;
  const check = () => { if (signal?.aborted) throw new DOMException('Exporten avbröts.', 'AbortError'); if (failure) throw failure; };
  const startPlayback = () => abortable(signal, () => video.play(), () => releaseVideo(video));
  const stopRecorder = () => { if (recorder && recorder.state !== 'inactive') { try { recorder.stop(); } catch {} } };
  const cancel = () => { gain?.gain.setValueAtTime(0, audioContext.currentTime); video.pause(); finishActive?.(failure ?? new DOMException('Exporten avbröts.', 'AbortError')); stopRecorder(); };
  signal?.addEventListener('abort', cancel, { once: true });
  try {
    check(); await loadVideo(video, source.url, signal); check();
    // Recorder receives only the rendered canvas and this isolated audio route.
    // The audio destination is deliberately never connected to speakers.
    const emitFrame = time => { renderFrame(ctx, video, time, edits.covers, edits.crop); stream.getVideoTracks()[0].requestFrame?.(); };
    if (snapshot.audio !== false) { audioContext = new AudioContext(); gain = audioContext.createGain(); gain.gain.value = 0; const destination = audioContext.createMediaStreamDestination(); audioStream = destination.stream; audioContext.createMediaElementSource(video).connect(gain); gain.connect(destination); await abortable(signal, () => audioContext.resume()); } else video.muted = true;
    const mimeType = chooseMime(); sink = await abortable(signal, () => store.createSink({ type: mimeType, onError: error => { failure = error; cancel(); } }), late => late.abort()); check();
    let completed = 0;
    for (const range of edits.ranges) {
      check(); video.pause(); if (gain) gain.gain.setValueAtTime(0, audioContext.currentTime);
      if (recorder?.state === 'recording') { const paused = waitEvent(recorder, 'pause', { signal }); recorder.pause(); await paused; }
      await seekVideo(video, range.start, signal); check(); renderFrame(ctx, video, range.start, edits.covers, edits.crop);
      // Decoder startup can be delayed. Keep the recorder inactive/paused and
      // audio silent until playback has actually started for this interval.
      await startPlayback(); check();
      if (!recorder) {
        // captureStream queues an initial canvas frame. Create it only after
        // seek/play/cache startup, otherwise that old frame predates audio and
        // stretches the muxed timeline by the entire startup delay.
        renderFrame(ctx, video, video.currentTime, edits.covers, edits.crop);
        stream = canvas.captureStream(20);
        audioStream?.getAudioTracks().forEach(track => stream.addTrack(track));
        recorder = new MediaRecorder(stream, { mimeType, videoBitsPerSecond: 2_000_000, audioBitsPerSecond: 96_000 });
        ended = new Promise((resolve, reject) => { recorder.addEventListener('stop', () => { stopped = true; resolve(); }, { once: true }); recorder.addEventListener('error', event => { failure = event.error ?? new Error('Videokodningen misslyckades.'); cancel(); reject(failure); }, { once: true }); }); ended.catch(() => {});
        recorder.addEventListener('dataavailable', event => { if (event.data.size && !signal?.aborted) sink.append(event.data).catch(error => { failure = error; cancel(); }); });
      }
      if (recorder.state === 'inactive') { recorder.start(250); recorderStarted = true; } else { const resumed = waitEvent(recorder, 'resume', { signal }); recorder.resume(); await resumed; }
      emitFrame(video.currentTime);
      if (gain) gain.gain.setValueAtTime(1, audioContext.currentTime);
      await new Promise((resolve, reject) => {
        let done = false;
        const finish = error => { if (done) return; done = true; finishActive = undefined; clearTimeout(guard); clearTimeout(frameTimer); if (frameId !== undefined) video.cancelVideoFrameCallback?.(frameId); frameId = undefined; video.pause(); if (gain) gain.gain.setValueAtTime(0, audioContext.currentTime); if (recorder.state === 'recording') recorder.pause(); signal?.removeEventListener('abort', abort); error ? reject(error) : resolve(); }; finishActive = finish;
        const abort = () => finish(new DOMException('Exporten avbröts.', 'AbortError'));
        signal?.addEventListener('abort', abort, { once: true });
        // End before the next decoded frame/audio boundary. This small codec guard
        // avoids leaking a frame or queued audio from a removed interval.
        const boundary = Math.max(range.start, range.end - Math.min(.065, (range.end - range.start) / 4));
        // Detached videos can stop receiving presentation callbacks. An export
        // clock requests at most one rendered frame per 50ms, including the first
        // frame after recorder start/resume, without depending on page painting.
        const draw = () => { if (done) return; try { check(); const time = video.currentTime; if (time >= boundary || video.ended || recorder.state === 'inactive') return finish(failure); emitFrame(time); onProgress(Math.min(1, (completed + time - range.start) / duration)); frameTimer = setTimeout(draw, 50); } catch (error) { finish(error); } };
        frameTimer = setTimeout(draw, 50);
        // Follow decoded media time, rather than treating a wall-clock deadline
        // as proof of completion. A busy decoder can advance more slowly.
        let lastTime = video.currentTime, lastProgress = performance.now();
        const watchProgress = () => {
          if (done) return;
          const time = video.currentTime;
          if (time >= boundary || video.ended) return finish(failure);
          // Chromium can pause a detached video without any script call; restart it.
          if (video.paused && !video.ended) video.play().catch(() => {}); if (time > lastTime + .005) { lastTime = time; lastProgress = performance.now(); }
          if (performance.now() - lastProgress > 10000) return finish(new Error('Videons uppspelning stannade under exporten. Prova igen; källan finns kvar.'));
          guard = setTimeout(watchProgress, Math.max(10, Math.min(250, (boundary - time) * 1000)));
        };
        guard = setTimeout(watchProgress, Math.max(10, Math.min(250, (boundary - video.currentTime) * 1000)));
        if (signal?.aborted) abort();
      });
      completed += range.end - range.start; onProgress(Math.min(1, completed / duration));
    }
    check(); stopRecorder(); await ended; check(); result = await abortable(signal, () => sink.close(), late => late.dispose()); check(); if (!result.size) throw new Error('Exporten blev tom. Originalet har inte använts som reserv.'); onProgress(1); check(); return result;
  } catch (error) { stopRecorder(); if (recorderStarted && !stopped) await ended.catch(() => {}); const cleanup = result ? result.dispose() : sink?.abort(); if (signal?.aborted) Promise.resolve(cleanup).catch(() => {}); else await cleanup; throw error; }
  finally { signal?.removeEventListener('abort', cancel); clearTimeout(guard); clearTimeout(frameTimer); if (frameId !== undefined) video.cancelVideoFrameCallback?.(frameId); stopTracks(stream); stopTracks(audioStream); releaseVideo(video); if (audioContext) await audioContext.close().catch(() => {}); canvas.width = 1; canvas.height = 1; }
}
