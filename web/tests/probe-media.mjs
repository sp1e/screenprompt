import { spawnSync } from 'node:child_process';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';

function run(command,args,maxBuffer=16*1024*1024) {
  const result=spawnSync(command,args,{windowsHide:true,maxBuffer});
  if(result.status!==0) throw Error(`${command}: ${result.error?.message||result.signal||result.stderr?.toString()}`);
  return result.stdout;
}
export function probe(path) {
  const result=JSON.parse(run('ffprobe',['-v','error','-show_format','-show_streams','-of','json',path]).toString());
  if(!Number.isFinite(Number(result.format.duration))){
    const {packets}=JSON.parse(run('ffprobe',['-v','error','-show_packets','-show_entries','packet=pts_time,duration_time','-of','json',path]).toString());
    const ends=packets.map(p=>Number(p.pts_time)+Number(p.duration_time||0)).filter(Number.isFinite);
    assert.ok(ends.length,'No decodable packet timeline');result.format.duration=String(Math.max(...ends));result.durationMethod='packet end timestamps (streaming WebM has no duration header)';
  }else result.durationMethod='container';
  return result;
}
export function frame(path,time,size='320:180') {
  return run('ffmpeg',['-v','error','-ss',String(time),'-i',path,'-frames:v','1','-vf',`scale=${size}`,'-f','rawvideo','-pix_fmt','rgb24','pipe:1']);
}
function pixel(bytes,x,y) { const offset=(Math.floor(y*180)*320+Math.floor(x*320))*3; return [...bytes.subarray(offset,offset+3)]; }
function magnitude(samples,hz,rate=48000) {
  let real=0,imag=0;
  for(let i=0;i<samples.length;i++){const angle=2*Math.PI*hz*i/rate;real+=samples[i]*Math.cos(angle);imag-=samples[i]*Math.sin(angle);}
  return 2*Math.hypot(real,imag)/samples.length;
}
export function audioTones(path,frequencies=[440,660,880]){
  const pcm=run('ffmpeg',['-v','error','-i',path,'-vn','-ac','1','-ar','48000','-f','f32le','pipe:1']);
  const floats=new Float32Array(pcm.buffer.slice(pcm.byteOffset,pcm.byteOffset+pcm.byteLength));return Object.fromEntries(frequencies.map(hz=>[hz,magnitude(floats,hz)]));
}
export async function verifyEditedFile(path) {
  const metadata=probe(path); const duration=Number(metadata.format.duration);
  assert.ok(Math.abs(duration-3)<0.45,`Expected 3s edited media ±0.45s, received ${duration}`);
  assert.ok(metadata.streams.some(s=>s.codec_type==='audio'),'Edited file has no audio');
  const samples=[];
  for(const time of [0.35,0.8,1.1,1.9,2.3,2.5]) {
    const bytes=frame(path,time); assert.equal(bytes.length,320*180*3,'Truncated decoded frame');
    const masked=pixel(bytes,0.2,0.2),outside=pixel(bytes,0.8,0.8);
    assert.ok(masked.every(v=>v<24),`Redaction leaked at ${time}: ${masked}`);
    if(time<1.2) assert.ok(outside[0]>150&&outside[1]<70&&outside[2]<70,`First segment not red: ${outside}`);
    if(time>1.8) assert.ok(outside[2]>150&&outside[0]<70&&outside[1]<70,`Second segment not blue: ${outside}`);
    assert.ok(!(outside[1]>100&&outside[0]<70&&outside[2]<70),'Removed green segment leaked');
    samples.push({time,masked,outside});
  }
  const allFrames=run('ffmpeg',['-v','error','-i',path,'-an','-vf','scale=80:45','-fps_mode','passthrough','-f','rawvideo','-pix_fmt','rgb24','pipe:1']);
  const frameBytes=80*45*3; const sequence=[];
  for(let offset=0;offset+frameBytes<=allFrames.length;offset+=frameBytes){
    const pos=offset+(36*80+64)*3; const [r,g,b]=allFrames.subarray(pos,pos+3);
    const color=r>150&&g<70&&b<70?'red':b>150&&r<70&&g<70?'blue':g>100&&r<70&&b<70?'green':'other';
    assert.notEqual(color,'green',`Removed green frame leaked at decoded frame ${sequence.length}`);
    sequence.push(color);
  }
  assert.ok(sequence.includes('red')&&sequence.includes('blue'),'Missing kept frame sequence');
  const firstBlue=sequence.indexOf('blue');
  assert.ok(!sequence.slice(firstBlue).includes('red'),'Kept segment order reversed');
  const tones=audioTones(path);
  assert.ok(tones[440]>0.005&&tones[880]>0.005,`Kept tones absent: ${JSON.stringify(tones)}`);
  assert.ok(tones[660]<Math.min(tones[440],tones[880])*0.15,`Removed tone leaked: ${JSON.stringify(tones)}`);
  const bytes=await readFile(path);
  return {duration,bytes:bytes.length,sha256:createHash('sha256').update(bytes).digest('hex'),samples,sequence,tones,codecs:metadata.streams.map(s=>s.codec_name),tolerance:{seconds:0.45,blackChannelMax:23,removedToneRatioMax:0.15,removedGreenFramesMax:0}};
}
