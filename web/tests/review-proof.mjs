import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { assertRemovedTone,audioSamples,frame,probe,verifyEditedFile } from './probe-media.mjs';

function ffmpeg(args,options={}){const result=spawnSync('ffmpeg',['-v','error','-y',...args],{windowsHide:true,maxBuffer:64*1024*1024,...options});if(result.status!==0)throw Error(result.error?.message||result.stderr?.toString());return result.stdout;}
// 1 s blue, 1 s red, 2 s green at 30 fps: red is the secret, and it borders another colour on both sides.
function makeSecret(path){ffmpeg(['-f','lavfi','-i','color=c=blue:s=640x360:r=30:d=1','-f','lavfi','-i','color=c=red:s=640x360:r=30:d=1','-f','lavfi','-i','color=c=lime:s=640x360:r=30:d=2','-filter_complex','[0:v][1:v][2:v]concat=n=3:v=1:a=0[v]','-map','[v]','-c:v','libx264','-pix_fmt','yuv420p',path]);return path;}
function decodedColours(path,x,y){
  const raw=ffmpeg(['-i',path,'-an','-vf','scale=80:45','-fps_mode','passthrough','-f','rawvideo','-pix_fmt','rgb24','pipe:1'],{encoding:null}),size=80*45*3,colours=[];
  for(let offset=0;offset+size<=raw.length;offset+=size){const at=offset+(Math.floor(y*45)*80+Math.floor(x*80))*3,[r,g,b]=raw.subarray(at,at+3);colours.push(r>90&&r>g&&r>b?'red':b>90&&b>r&&b>g?'blue':g>90&&g>r&&g>b?'green':'black');}
  return colours;
}
// Red for 0,2 s and green for 0,2 s in turn, so the export passes ten covered moments with a new phase each time.
function makeBlinking(path){ffmpeg(['-f','lavfi','-i','color=c=lime:s=640x360:r=30:d=4','-vf',"drawbox=x=0:y=0:w=640:h=360:color=red:t=fill:enable='lt(mod(n,12),6)'",'-c:v','libx264','-pix_fmt','yuv420p',path]);return path;}
export async function reviewChecks({check,context,Workspace,ROOT,OUT,baseURL,errors}){
  const three=join(ROOT,'artifacts/verification/phase4/three-segments.mp4'),secret=makeSecret(join(OUT,'secret-in-the-middle.mp4')),blinking=makeBlinking(join(OUT,'blinking-secret.mp4'));
  const page=await context.newPage();page.on('pageerror',error=>errors.push(error.message));const app=new Workspace(page,OUT);await page.goto(baseURL);await app.ready();
  const text=id=>app.id(id).textContent(),waitStatus=pattern=>page.waitForFunction(source=>new RegExp(source).test(document.querySelector('#status').textContent),pattern.source,{timeout:12000});
  const fields=async values=>{for(const [id,value] of Object.entries(values))await app.number(id,value);};
  const goTo=async time=>{await page.evaluate(value=>{const seek=document.querySelector('#seek');seek.value=String(value);seek.dispatchEvent(new Event('input'));},time);await page.waitForFunction(value=>{const video=document.querySelector('#source-video');return !video.seeking&&Math.abs(video.currentTime-value)<.05;},time);};
  // The answer to the question may come after setInputFiles returns, so the listener stays until the new video is shown.
  const load=path=>dialogs(true,async()=>{await page.evaluate(()=>{document.querySelector('#status').textContent='';});await app.id('import-video').setInputFiles(path);await waitStatus(/^Videon är klar att granska/);await app.go('review');});
  const threeEdits=async()=>{await load(three);await fields({'trim-start':.5,'trim-end':5.5});await app.id('apply-trim').click();await fields({'cut-start':2,'cut-end':4});await app.id('add-cut').click();await fields({'cover-start':0,'cover-end':6,'cover-x':.1,'cover-y':.1,'cover-width':.2,'cover-height':.2});await app.id('add-cover').click();};
  const coverPixels=async(canvas,x,y)=>app.id(canvas).evaluate((node,[u,v])=>[...node.getContext('2d').getImageData(Math.floor(u*node.width),Math.floor(v*node.height),1,1).data].slice(0,3),[x,y]);
  const dialogs=(answer,action)=>app.asked(answer,action);
  // Every export plays a detached video; the hook hands the test that element.
  await page.evaluate(()=>{const play=HTMLMediaElement.prototype.play;HTMLMediaElement.prototype.play=function(){if(!this.isConnected)window.__exported=this;return play.call(this);};});
  try{
    await check('a cover that starts and ends inside the video hides every picture of its time',async()=>{
      const runs=[];
      for(let run=1;run<=3;run++){
        await load(secret);await fields({'cover-start':1,'cover-end':2,'cover-x':0,'cover-y':0,'cover-width':.5,'cover-height':1});await app.id('add-cover').click();
        const file=await app.export(`timed-cover-${run}.webm`),hidden=decodedColours(file,.25,.5),open=decodedColours(file,.75,.5);
        assert.deepEqual(hidden.flatMap((colour,i)=>colour==='red'?[i]:[]),[],`Pictures of the covered second left uncovered: ${hidden}`);assert.ok(open.includes('red')&&hidden.includes('black')&&hidden.includes('blue')&&hidden.includes('green'),'Only the covered second is covered');runs.push(hidden.length);
      }
      return runs;
    });
    await check('ten short covers in a row hide every picture of their time',async()=>{
      const covers=Array.from({length:10},(_,i)=>({start:Math.round(i*400)/1000,end:Math.round(i*400+200)/1000,x:0,y:0,width:.5,height:1,kind:'cover',color:'#000000'})),runs=[];
      const file=join(OUT,'blinking-edits.json');await writeFile(file,JSON.stringify({format:'screenprompt-web-edits',version:1,video:{duration:4,width:640,height:360},edits:{start:0,end:4,cuts:[],covers,crop:{x:0,y:0,width:1,height:1}},markers:[]}));
      for(let run=1;run<=2;run++){
        await load(blinking);await app.id('open-edits').setInputFiles(file);await page.waitForFunction(()=>document.querySelectorAll('#cover-list li').length===10);
        const path=await app.export(`blinking-${run}.webm`),hidden=decodedColours(path,.25,.5),open=decodedColours(path,.75,.5);assert.equal(hidden.filter(colour=>colour==='red').length,0,`Covered pictures left open: ${hidden}`);assert.ok(open.includes('red')&&hidden.includes('green'));runs.push(hidden.length);
      }
      return runs;
    });
    await check('a cut inside the video exports none of its pictures',async()=>{
      await load(secret);await fields({'cut-start':1,'cut-end':2});await app.id('add-cut').click();
      const colours=decodedColours(await app.export('cut-secret.webm'),.5,.5);assert.ok(!colours.includes('red')&&colours.includes('blue')&&colours.includes('green'),String(colours));return colours.length;
    });
    await check('a busy page at a cut lets no removed picture or sound into the export',async()=>{
      await threeEdits();await page.evaluate(()=>{window.__exported=null;const timer=setInterval(()=>{if(!window.__exported||window.__exported.currentTime<1.8)return;clearInterval(timer);const until=performance.now()+700;while(performance.now()<until);},5);});
      // The recorder keeps running while the page is busy, so the export may be longer. The extra time is a still without sound.
      const file=await app.export('busy-page.webm'),colours=decodedColours(file,.8,.8);assert.ok(!colours.includes('green')&&colours.includes('red')&&colours.includes('blue'),String(colours));return assertRemovedTone(audioSamples(file));
    });
    await check('very short kept intervals export without the time around them',async()=>{
      await load(three);await fields({'trim-start':1.9,'trim-end':4.1});await app.id('apply-trim').click();await fields({'cut-start':1.98,'cut-end':4.02});await app.id('add-cut').click();
      const file=await app.export('short-intervals.webm'),colours=decodedColours(file,.5,.5);assert.ok(!colours.includes('green')&&colours.includes('red')&&colours.includes('blue'),String(colours));return {colours,duration:probe(file).format.duration};
    });
    await check('an export pauses while the tab is hidden and continues with the same content',async()=>{
      await threeEdits();await page.evaluate(()=>{window.__exported=null;window.__hidden=false;Object.defineProperty(document,'hidden',{configurable:true,get:()=>window.__hidden});window.__show=hidden=>{window.__hidden=hidden;document.dispatchEvent(new Event('visibilitychange'));};});
      try{
        const exported=app.export('hidden-tab.webm');await page.waitForFunction(()=>window.__exported?.currentTime>1);await page.evaluate(()=>window.__show(true));await waitStatus(/Exporten är pausad\. Visa ScreenPrompt-fliken/);
        const at=await page.evaluate(()=>window.__exported.currentTime);await page.waitForTimeout(1500);assert.equal(await page.evaluate(()=>window.__exported.paused&&window.__exported.currentTime),at);await page.evaluate(()=>window.__show(false));
        return await verifyEditedFile(await exported);
      }finally{await page.evaluate(()=>{delete document.hidden;});}
    });
    await check('an export that is older than the edits cannot be downloaded until they match again',async()=>{
      await load(three);await app.number('trim-end',1);await app.id('apply-trim').click();await app.export('stale.webm');const ready=await text('export-info');assert.match(ready,/Redigerad video klar/);
      await fields({'cover-start':0,'cover-end':1});await app.id('add-cover').click();assert.equal(await app.id('download-video').isDisabled(),true);assert.match(await text('export-info'),/äldre än redigeringarna/);
      await app.id('cover-list').getByRole('button',{name:'Ta bort svart ruta 1',exact:true}).click();assert.equal(await app.id('download-video').isDisabled(),false);assert.equal(await text('export-info'),ready);
      await app.id('export-audio').click();assert.equal(await app.id('download-video').isDisabled(),true);await app.id('export-audio').click();assert.equal(await app.id('download-video').isDisabled(),false);
    });
    await check('Ta bild during a jump waits for the picture that belongs to the new time',async()=>{
      await load(three);await fields({'cover-start':2,'cover-end':4,'cover-x':0,'cover-y':0,'cover-width':1,'cover-height':1});await app.id('add-cover').click();await goTo(3);assert.ok((await coverPixels('review-canvas',.5,.5)).every(v=>v<16));
      await page.evaluate(()=>{const seek=document.querySelector('#seek');seek.value='1';seek.dispatchEvent(new Event('input'));document.querySelector('#capture-frame').click();});await app.id('annotation-view').waitFor({state:'visible'});
      const [red,green]=await coverPixels('annotation-canvas',.5,.5);assert.ok(red>150&&green<70,`The image shows covered content: ${red}, ${green}`);await app.id('close-annotation').click();await app.id('annotation-view').waitFor({state:'hidden'});
    });
    await check('a click or a right click in the picture leaves the cover fields alone',async()=>{
      await load(three);await fields({'cover-x':.3,'cover-y':.4,'cover-width':.25,'cover-height':.35});const values=()=>page.evaluate(()=>['x','y','width','height'].map(key=>document.querySelector(`#cover-${key}`).value)),before=await values();
      await app.tab('cover');await app.id('review-canvas').scrollIntoViewIfNeeded();const box=await app.id('review-canvas').boundingBox(),x=box.x+box.width/2,y=box.y+box.height/2;
      await page.mouse.click(x,y);assert.deepEqual(await values(),before);
      await page.mouse.move(x,y);await page.mouse.down({button:'right'});await page.mouse.move(x+40,y+40);await page.mouse.up({button:'right'});await page.keyboard.press('Escape');assert.deepEqual(await values(),before);
      await page.mouse.move(x,y);await page.mouse.down();await page.mouse.move(x+60,y+1);await page.mouse.up();assert.deepEqual(await values(),before);assert.match(await text('status'),/för smal/);
    });
    await check('pause works while playback jumps past a cut',async()=>{
      await load(three);await fields({'cut-start':1,'cut-end':4});await app.id('add-cut').click();await goTo(.7);
      await page.evaluate(()=>{const video=document.querySelector('#source-video');window.__hops=0;const pause=()=>{if(video.currentTime<3.9)return;video.removeEventListener('seeking',pause);window.__hops++;document.querySelector('#play-pause').click();};video.addEventListener('seeking',pause);});
      await app.id('play-pause').click();await page.waitForFunction(()=>window.__hops===1);await page.waitForTimeout(600);
      assert.deepEqual(await page.evaluate(()=>[document.querySelector('#source-video').paused,document.querySelector('#play-label').textContent]),[true,'Spela']);
    });
    await check('Rensa arbete during an image series ends the series at once and without an error',async()=>{
      await load(three);for(const time of [1,2.5,5]){await goTo(time);await app.id('mark-playhead').click();}
      await page.evaluate(()=>{const video=document.querySelector('#source-video'),go=document.querySelector('#question-go');video.addEventListener('seeking',()=>{document.querySelector('#reset-work').click();go.click();},{once:true});document.querySelector('#capture-markers').click();});
      await page.waitForFunction(()=>document.querySelector('#source-info').textContent==='Ingen video vald.');await load(three);assert.equal(await app.id('capture-frame').isDisabled(),false,'The series no longer holds the image buttons');
      await page.waitForTimeout(10500);assert.equal(await app.failed(),false,await text('status'));assert.equal(await app.id('image-list').locator('li').count(),0);
    });
    await check('changes to the image list during an image series show at once',async()=>{
      const rows=()=>app.id('image-list').locator('li').count(),hold=()=>page.evaluate(()=>{const original=HTMLCanvasElement.prototype.toBlob;window.__heldBlobs=[];window.__releaseBlobs=()=>{HTMLCanvasElement.prototype.toBlob=original;for(const run of window.__heldBlobs.splice(0))run();};HTMLCanvasElement.prototype.toBlob=function(...args){window.__heldBlobs.push(()=>original.apply(this,args));};});
      await load(three);for(const time of [1,2.5]){await goTo(time);await app.id('mark-playhead').click();}
      await app.id('capture-markers').click();await page.waitForFunction(()=>document.querySelector('#image-count').textContent==='2 / 12');
      await hold();await app.id('capture-markers').click();await page.waitForFunction(()=>window.__heldBlobs.length>0);
      assert.equal(await page.evaluate(()=>{const button=document.querySelector('#image-list [aria-label="Ta bort bild 1"]');button.click();return document.querySelectorAll('#image-list li').length;}),1,'The removed image leaves the list during the series');
      await page.evaluate(()=>{document.querySelector('#reset-work').click();document.querySelector('#question-go').click();});await page.waitForFunction(()=>document.querySelector('#source-info').textContent==='Ingen video vald.');
      assert.equal(await rows(),0,'Cleared images stayed in the list');await page.evaluate(()=>window.__releaseBlobs());await page.waitForTimeout(500);assert.equal(await rows(),0);assert.equal(await app.failed(),false,await text('status'));
    });
    await check('a failed import puts the old video back at the same place',async()=>{
      await load(three);await goTo(3);const source=await text('source-info');
      await page.evaluate(()=>{const video=document.querySelector('#source-video'),load=video.load;video.load=function(){delete video.load;load.call(video);video.dispatchEvent(new Event('error'));};});
      await app.pick(secret);await page.waitForFunction(()=>document.querySelector('#status-row').classList.contains('f')&&document.documentElement.dataset.job==='idle');
      assert.equal(await text('source-info'),source);assert.ok(Math.abs(await page.evaluate(()=>document.querySelector('#source-video').currentTime)-3)<.05);const [red,green]=await coverPixels('review-canvas',.5,.5);assert.ok(green>150&&red<70);
    });
    await check('long pasted text is refused with the reason and is never cut silently',async()=>{
      const long='å'.repeat(131073);
      for(const [id,button] of [['prompt-draft',null],['original-input','commit-original']]){
        await app.id(id).focus();const kept=await page.evaluate(([field,value])=>{const node=document.querySelector(`#${field}`);node.focus();document.execCommand('insertText',false,value);return node.value.length;},[id,long]);assert.equal(kept,long.length,id);
        if(button)await app.id(button).click();assert.equal(await app.failed(),true,id);assert.match(await text('status'),/131\s?072|128/);await app.id(id).fill('');
      }
    });
    await check('the preserved original is replaced only after a yes and never by an empty field',async()=>{
      await app.id('original-input').fill('Första underlaget');await app.id('commit-original').click();assert.equal(await app.id('original-text').inputValue(),'Första underlaget');
      await app.id('original-input').fill('');await app.id('commit-original').click();assert.equal(await app.id('original-text').inputValue(),'Första underlaget');assert.match(await text('status'),/Skriv eller klistra in/);
      await app.id('original-input').fill('Andra underlaget');for(const button of ['commit-original','generate-draft']){const asked=await dialogs(false,()=>app.id(button).click());assert.equal(asked.length,1,button);assert.match(asked[0],/^Ersätt det bevarade originalunderlaget\?/);assert.equal(await app.id('original-text').inputValue(),'Första underlaget');}
      assert.equal((await dialogs(true,()=>app.id('commit-original').click())).length,1);assert.equal(await app.id('original-text').inputValue(),'Andra underlaget');
    });
    const record=async(seconds=1)=>{await app.id('start-recording').click();await page.waitForFunction(value=>!document.querySelector('#stop-recording').disabled&&Number(document.querySelector('#recording-clock').textContent.split(':')[1])>=value,seconds);};
    await check('a question never stops a running recording',async()=>{
      await app.reset();await app.id('original-input').fill('Underlag');await app.id('commit-original').click();await record();await app.id('original-input').fill('Nytt underlag');
      const asked=await dialogs(true,async()=>{await app.id('reset-work').click();await waitStatus(/Stoppa eller avbryt inspelningen först/);await app.id('commit-original').click();});assert.deepEqual(asked,[]);
      assert.equal(await page.evaluate(()=>document.documentElement.dataset.job),'capture');await app.id('stop-recording').click();await page.waitForFunction(()=>!document.querySelector('#export-video').disabled);
    });
    await check('a recording is asked about even after its download has started',async()=>{
      assert.match(await text('source-info'),/Inspelning/);let asked=await dialogs(false,async()=>{await app.id('import-video').setInputFiles(three);await waitStatus(/Den öppna videon är kvar/);});assert.match(asked[0],/^Ersätta den öppna videon med filen\? Inspelningen är inte nedladdad och försvinner\./);
      const download=page.waitForEvent('download');await app.id('download-original').click();await(await download).cancel();
      asked=await dialogs(false,async()=>{await app.id('import-video').setInputFiles(three);await waitStatus(/Den öppna videon är kvar/);});assert.equal(asked.length,1);assert.match(asked[0],/^Ersätta den öppna videon med filen\? Kontrollera att originalet är sparat på datorn\./);assert.match(await text('source-info'),/Inspelning/);
    });
    await check('a recording that cannot be opened is kept for download',async()=>{
      await app.reset();await record();await page.evaluate(()=>{const create=URL.createObjectURL;URL.createObjectURL=()=>{URL.createObjectURL=create;return create(new Blob(['broken'],{type:'video/webm'}));};});await app.id('stop-recording').click();await waitStatus(/Välj Ladda ned inspelningen/);
      assert.equal(await app.id('download-rescue').isVisible(),true);const pending=page.waitForEvent('download');await app.id('download-rescue').click();const path=join(OUT,'rescued.webm');await(await pending).saveAs(path);assert.ok(Number(probe(path).format.duration)>.8);assert.ok(frame(path,.3).some(value=>value>40));
      const asked=await dialogs(false,async()=>{await app.id('start-recording').click();await waitStatus(/Inspelningen är kvar/);});assert.match(asked[0],/^Starta en ny inspelning\? Inspelningen som inte gick att öppna försvinner/);assert.equal(await app.id('download-rescue').isVisible(),true);
      await app.reset();await app.id('download-rescue').waitFor({state:'hidden'});
    });
    await check('cancelling the check of a finished recording keeps the recording',async()=>{
      await record();await page.evaluate(()=>{const create=URL.createObjectURL;URL.createObjectURL=blob=>{URL.createObjectURL=create;document.getElementById('cancel-job').click();return create(blob);};});await app.id('stop-recording').click();await waitStatus(/avbröts\. Inspelningen finns kvar\. Välj Ladda ned inspelningen/);
      const pending=page.waitForEvent('download');await app.id('download-rescue').click();const path=join(OUT,'cancelled-check.webm');await(await pending).saveAs(path);assert.ok(Number(probe(path).format.duration)>.8);
      await app.reset();await app.id('download-rescue').waitFor({state:'hidden'});
    });
    await check('only imports have the five-minute limit, with and without a duration in the file',async()=>{
      const args=['-f','lavfi','-i','testsrc=s=64x36:r=2:d=303','-c:v','libvpx','-deadline','realtime','-b:v','20k'],results=[];
      for(const [name,extra] of [['long.webm',[]],['long-live.webm',['-live','1']]]){
        ffmpeg([...args,...extra,join(OUT,name)]);await page.evaluate(()=>{const input=document.createElement('input');input.type='file';input.id='probe-file';document.body.append(input);});await page.locator('#probe-file').setInputFiles(join(OUT,name));
        const result=await page.evaluate(async()=>{const {validateMediaBlob}=await import('/lib/media.mjs'),input=document.querySelector('#probe-file'),file=input.files[0];input.remove();const read=options=>validateMediaBlob(file,options).then(value=>value.duration,error=>error.message);return [await read(),await read({seconds:Infinity})];});
        assert.match(String(result[0]),/högst fem minuter/,name);assert.ok(Math.abs(result[1]-303)<1.5,`${name}: ${result[1]}`);results.push(result[1]);
      }
      return results;
    });
    await check('the capture clock keeps its pace without the page timers, under the page policy',async()=>{
      const ticks=await page.evaluate(async()=>{const {steadyInterval}=await import('/lib/media.mjs'),interval=window.setInterval,wait=ms=>new Promise(done=>setTimeout(done,ms));let count=0;window.setInterval=()=>0;const stop=steadyInterval(()=>count++,50);window.setInterval=interval;await wait(1500);stop();const running=count;await wait(200);return {running,after:count-running};});
      assert.ok(ticks.running>=12,JSON.stringify(ticks));assert.equal(ticks.after,0);return ticks;
    });
  }finally{await page.close({runBeforeUnload:false});}
}
