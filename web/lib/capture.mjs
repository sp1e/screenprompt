import { LIMITS, fitSize } from './domain.mjs';
import { chooseMime, releaseVideo, steadyInterval, stopTracks } from './media.mjs';
export class CaptureSession {
  constructor(store) { this.store = store; this.cancelled = false; this.stopping = false; this.streams = []; this.state = 'idle'; this.markers = []; this.cancellation = new Promise(resolve => { this.resolveCancellation = resolve; }); }
  cancel() { this.cancelled = true; this.resolveCancellation(); this.stop(); this.streams.forEach(stopTracks); }
  // Marks the recorder clock while recording; review turns the times into images after stop.
  mark() { if (this.state !== 'recording' || this.markers.length >= LIMITS.markers) return null; const time = (performance.now() - this.startedAt) / 1000; this.markers.push(time); return time; }
  stop() { this.stopping = true; if (this.recorder?.state !== 'inactive') { try { this.recorder?.stop(); } catch {} } }
  async start({ displayPromise, microphone = true, computerAudio = true, onState = () => {}, onTick = () => {} }) {
    let sink, video, canvas, canvasStream, audioContext, stopTimer, failure, result, displayTrack;
    const displayEnded = () => { if (this.state === 'recording' || this.state === 'processing') this.stop(); else this.cancel(); };
    const check = () => { if (this.cancelled || this.stopping) throw new DOMException('Inspelningen avbröts.', 'AbortError'); };
    const startup = (promise, releaseLate) => Promise.race([
      Promise.resolve(promise).then(async value => {
        if (this.cancelled || this.stopping) {
          // A browser operation can settle after cancellation. Dispose its
          // result without making the cancelled caller wait for that operation.
          try { await releaseLate?.(value); } catch {}
          check();
        }
        return value;
      }),
      this.cancellation.then(() => { throw new DOMException('Inspelningen avbröts.', 'AbortError'); })
    ]);
    const own = promise => startup(Promise.resolve(promise).then(stream => { this.streams.push(stream); return stream; }), stopTracks);
    const state = (value, details = {}) => { this.state = value; onState(value, details); };
    try {
      state('choosing'); const display = await own(displayPromise); check();
      displayTrack = display.getVideoTracks()[0];
      if (!displayTrack) throw new Error('Webbläsaren gav ingen bildkälla. Välj en skärm, ett fönster eller en flik.');
      displayTrack.addEventListener('ended', displayEnded);
      if (displayTrack.readyState === 'ended') displayEnded();
      check();
      let mic;
      if (microphone) { state('microphone'); try { mic = await own(navigator.mediaDevices.getUserMedia({ audio: true, video: false })); } catch (error) { if (this.cancelled || this.stopping) check(); throw new Error('Mikrofonen kunde inte användas. Tillåt mikrofonen eller stäng av reglaget och börja om.', { cause: error }); } if (!mic.getAudioTracks().length) throw new Error('Mikrofonen gav inget ljudspår.'); }
      check();
      const track = displayTrack;
      try { await startup(track.applyConstraints({ width: { ideal: 1280, max: 1280 }, height: { ideal: 720, max: 720 }, frameRate: { ideal: 20, max: 20 } })); } catch { check(); }
      check();
      video = document.createElement('video'); video.muted = true; video.playsInline = true; video.srcObject = display; await startup(video.play(), () => releaseVideo(video)); check();
      const settings = track.getSettings(); const size = fitSize(video.videoWidth || settings.width || 1280, video.videoHeight || settings.height || 720);
      const needsNormalization = video.videoWidth > 1280 || video.videoHeight > 720 || !Number.isFinite(settings.frameRate) || settings.frameRate > 20.01;
      let ctx;
      if (needsNormalization) { canvas = document.createElement('canvas'); Object.assign(canvas, size); ctx = canvas.getContext('2d', { alpha: false }); if (!canvas.captureStream) throw new Error('Webbläsaren kan inte normalisera den valda källan till 720p20.'); ctx.drawImage(video, 0, 0, size.width, size.height); canvasStream = canvas.captureStream(20); }
      else canvasStream = new MediaStream([track]);
      this.streams.push(canvasStream);
      const audioTracks = [...(computerAudio ? display.getAudioTracks() : []), ...(mic?.getAudioTracks() ?? [])];
      if (audioTracks.length) { audioContext = new AudioContext(); const destination = audioContext.createMediaStreamDestination(); destination.stream.getAudioTracks().forEach(t => canvasStream.addTrack(t)); for (const audioTrack of audioTracks) audioContext.createMediaStreamSource(new MediaStream([audioTrack])).connect(destination); await startup(audioContext.resume()); }
      check();
      const mimeType = chooseMime();
      sink = await startup(this.store.createSink({ type: mimeType, onError: error => { failure = error; this.stop(); } }), lateSink => lateSink.abort()); check();
      const recorder = this.recorder = new MediaRecorder(canvasStream, { mimeType, videoBitsPerSecond: 2_000_000, audioBitsPerSecond: 96_000 });
      const ended = new Promise((resolve, reject) => { recorder.addEventListener('stop', resolve, { once: true }); recorder.addEventListener('error', event => { failure = event.error ?? new Error('Inspelaren misslyckades.'); reject(failure); }, { once: true }); }); ended.catch(() => {});
      // Leave room for the recorder's final audio/video packets below the import
      // ceiling. The recorder's own chunks check it too, whatever the page timers do.
      const limit = seconds => { if (seconds >= LIMITS.seconds - 2) this.stop(); }, elapsed = () => (performance.now() - this.startedAt) / 1000;
      recorder.addEventListener('dataavailable', event => { limit(elapsed()); if (event.data.size && !this.cancelled) sink.append(event.data).catch(error => { failure = error; this.stop(); }); });
      recorder.start(250); this.startedAt = performance.now();
      state('recording', { microphone: mic?.getAudioTracks().length ?? 0, computerAudio: computerAudio ? display.getAudioTracks().length : 0, requestedMicrophone: microphone, requestedComputerAudio: computerAudio, width: size.width, height: size.height, type: recorder.mimeType });
      // The tab is hidden during most recordings, so the picture and the limit need a timer that keeps its pace there.
      stopTimer = steadyInterval(() => { if (recorder.state !== 'recording' || this.cancelled) return; ctx?.drawImage(video, 0, 0, size.width, size.height); const seconds = elapsed(); onTick(Math.min(LIMITS.seconds, seconds)); limit(seconds); }, ctx ? 50 : 100);
      await ended; stopTimer(); if (this.cancelled) throw new DOMException('Inspelningen avbröts.', 'AbortError'); if (failure) throw failure;
      state('processing'); result = await sink.close(); if (!result.size) { await result.dispose(); throw new Error('Inspelningen blev tom. Prova en annan källa.'); }
      state('complete'); return result;
    } catch (error) { if (sink) await sink.abort(); throw error; }
    finally { stopTimer?.(); displayTrack?.removeEventListener('ended', displayEnded); this.streams.forEach(stopTracks); if (video) releaseVideo(video); if (canvas) canvas.width = canvas.height = 1; if (audioContext) await audioContext.close().catch(() => {}); this.recorder = null; this.state = 'idle'; }
  }
}
export { validateMediaBlob } from './media.mjs';
