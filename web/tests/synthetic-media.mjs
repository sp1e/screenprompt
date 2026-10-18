// This fixture replaces only browser-owned device APIs. It never reads host media.
export function installSyntheticMedia() {
  const NativeAudio = window.AudioContext;
  const state = window.__synthetic = { tracks: [], contexts: [], canvases: [], sources: [], denial: '', noDesktopAudio: false, delayDisplay: false, delayMicrophone: false, release: null, releaseMicrophone: null, calls: [] };
  state.urls=new Set();state.animationFrames=new Set();state.videoFrames=new Set();state.intervals=new Set();state.timeouts=new Set();state.displayListeners=new Set();state.clipboard={text:'',items:[]};
  state.discardReleased=()=>{if(state.tracks.some(track=>track.readyState!=='ended')||state.contexts.some(context=>context.state!=='closed')||state.displayListeners.size)throw Error('Synthetic resources are still active');state.tracks.length=state.contexts.length=state.canvases.length=state.sources.length=state.recorderEvents.length=0;state.displayTrack=state.microphoneTrack=state.endDisplay=null;};
  const createURL=URL.createObjectURL.bind(URL),revokeURL=URL.revokeObjectURL.bind(URL);
  URL.createObjectURL=blob=>{const url=createURL(blob);state.urls.add(url);return url;};
  URL.revokeObjectURL=url=>{state.urls.delete(url);return revokeURL(url);};
  const requestFrame=window.requestAnimationFrame.bind(window),cancelFrame=window.cancelAnimationFrame.bind(window);
  window.requestAnimationFrame=fn=>{const id=requestFrame(time=>{state.animationFrames.delete(id);fn(time);});state.animationFrames.add(id);return id;};
  window.cancelAnimationFrame=id=>{state.animationFrames.delete(id);cancelFrame(id);};
  const interval=window.setInterval.bind(window),clear=window.clearInterval.bind(window);
  window.setInterval=(fn,ms,...args)=>{const id=interval(fn,ms,...args);state.intervals.add(id);return id;};
  window.clearInterval=id=>{state.intervals.delete(id);clear(id);};
  const timeout=window.setTimeout.bind(window),clearTimeoutNative=window.clearTimeout.bind(window);
  window.setTimeout=(fn,ms,...args)=>{const id=timeout(()=>{state.timeouts.delete(id);fn(...args);},ms);state.timeouts.add(id);return id;};
  window.clearTimeout=id=>{state.timeouts.delete(id);clearTimeoutNative(id);};
  const capture=HTMLCanvasElement.prototype.captureStream;
  HTMLCanvasElement.prototype.captureStream=function(...args){const stream=capture.apply(this,args);state.canvases.push(this);state.tracks.push(...stream.getTracks());return stream;};
  const record=MediaRecorder.prototype.start;state.recorderStarts=0;state.recorderEvents=[];
  MediaRecorder.prototype.start=function(...args){state.recorderStarts++;this.addEventListener('dataavailable',event=>state.recorderEvents.push({type:'data',bytes:event.data.size}));this.addEventListener('stop',()=>state.recorderEvents.push({type:'stop'}),{once:true});return record.apply(this,args);};
  const proto=HTMLVideoElement.prototype,videoRequest=proto.requestVideoFrameCallback,videoCancel=proto.cancelVideoFrameCallback;
  if(videoRequest){proto.requestVideoFrameCallback=function(fn){const id=videoRequest.call(this,(...args)=>{state.videoFrames.delete(id);fn(...args);});state.videoFrames.add(id);return id;};proto.cancelVideoFrameCallback=function(id){state.videoFrames.delete(id);videoCancel.call(this,id);};}
  Object.defineProperty(navigator,'clipboard',{configurable:true,value:{writeText:async text=>{state.clipboard.text=text;},write:async items=>{state.clipboard.items=items;}}});
  window.AudioContext = class extends NativeAudio {
    constructor(...args) { super(...args); state.contexts.push(this); }
    createMediaStreamDestination(...args) { const destination=super.createMediaStreamDestination(...args);state.tracks.push(...destination.stream.getTracks());return destination; }
  };
  function tone(hz) {
    const context = new AudioContext(); const dest=context.createMediaStreamDestination();
    const oscillator=context.createOscillator(); oscillator.frequency.value=hz;
    oscillator.connect(dest); oscillator.start(); void context.resume();
    const track=dest.stream.getAudioTracks()[0]; const stop=track.stop.bind(track);
    let stopped=false;track.stop=()=>{if(stopped)return;stopped=true;stop();oscillator.stop();void context.close();};
    return track;
  }
  async function display(options) {
    state.calls.push({api:'display',audio:!!options.audio});
    if(state.denial==='display') throw new DOMException('Synthetic chooser denied','NotAllowedError');
    const canvas=document.createElement('canvas'); canvas.width=state.width||640;canvas.height=state.height||360;
    state.sources.push({canvas,width:canvas.width,height:canvas.height});
    const ctx=canvas.getContext('2d'); let frame=0;
    const paint=()=>{ctx.fillStyle=['#ee3434','#35c45c','#344fee'][Math.floor(frame++/40)%3];ctx.fillRect(0,0,canvas.width,canvas.height);ctx.fillStyle='white';ctx.font='28px sans-serif';ctx.fillText('Synthetic source '+frame,32,60);state.frames=frame;};
    paint(); const timer=setInterval(paint,50); const stream=canvas.captureStream(20);
    const track=stream.getVideoTracks()[0]; const stop=track.stop.bind(track);
    // Emulate a display source that ignores size constraints to exercise normalization.
    if(state.forceNormalization) track.applyConstraints=async()=>{};
    track.stop=()=>{stop();clearInterval(timer);};state.displayTrack=track;
    const add=track.addEventListener.bind(track),remove=track.removeEventListener.bind(track);
    track.addEventListener=(type,listener,options)=>{if(type==='ended')state.displayListeners.add(listener);add(type,listener,options);};
    track.removeEventListener=(type,listener,options)=>{if(type==='ended')state.displayListeners.delete(listener);remove(type,listener,options);};
    state.endDisplay=()=>{track.stop();track.dispatchEvent(new Event('ended'));};
    if(options.audio&&!state.noDesktopAudio) stream.addTrack(tone(440));
    if(state.delayDisplay) await new Promise(resolve=>state.release=resolve);
    return stream;
  }
  async function microphone(options) {
    state.calls.push({api:'microphone',audio:!!options.audio});
    if(state.denial==='microphone') throw new DOMException('Synthetic microphone denied','NotAllowedError');
    if(state.delayMicrophone) await new Promise(resolve=>state.releaseMicrophone=resolve);
    const stream=new MediaStream([tone(880)]);state.microphoneTrack=stream.getAudioTracks()[0];return stream;
  }
  if(!navigator.mediaDevices) Object.defineProperty(navigator,'mediaDevices',{value:{},configurable:true});
  Object.defineProperty(navigator.mediaDevices,'getDisplayMedia',{value:display,configurable:true});
  Object.defineProperty(navigator.mediaDevices,'getUserMedia',{value:microphone,configurable:true});
}
