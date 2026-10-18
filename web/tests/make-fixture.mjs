import { spawnSync } from 'node:child_process';
import { mkdir } from 'node:fs/promises';
import { dirname } from 'node:path';
export async function makeFixture(output) {
  await mkdir(dirname(output),{recursive:true});
  const args=['-hide_banner','-loglevel','error','-y'];
  for(const color of ['red','lime','blue'])args.push('-f','lavfi','-i',`color=c=${color}:s=1280x720:r=20:d=2`);
  for(const hz of [440,660,880])args.push('-f','lavfi','-i',`sine=frequency=${hz}:sample_rate=48000:duration=2`);
  args.push('-filter_complex','[0:v][1:v][2:v]concat=n=3:v=1:a=0[v];[3:a][4:a][5:a]concat=n=3:v=0:a=1[a]','-map','[v]','-map','[a]','-c:v','libx264','-preset','ultrafast','-pix_fmt','yuv420p','-c:a','aac','-movflags','+faststart',output);
  const result=spawnSync('ffmpeg',args,{encoding:'utf8',windowsHide:true});if(result.status!==0)throw Error(result.error?.message||result.stderr);return output;
}
