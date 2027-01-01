import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdir,readFile,writeFile } from 'node:fs/promises';
import { homedir } from 'node:os';
import { resolve,join } from 'node:path';
import { pathToFileURL,fileURLToPath } from 'node:url';
import { crc32 } from 'node:zlib';
import { createHash } from 'node:crypto';
import { makeFixture } from './make-fixture.mjs';
import { installSyntheticMedia } from './synthetic-media.mjs';
import { audioTones,frame,probe,verifyEditedFile } from './probe-media.mjs';
import { reviewChecks } from './review-proof.mjs';
import { Workspace } from './workspace.mjs';
import { wayChecks } from './way-proof.mjs';

const ROOT=process.env.SCREENPROMPT_REPO || resolve(fileURLToPath(new URL('../../',import.meta.url)));
const option=flag=>{const index=process.argv.indexOf(flag);return index>=0?process.argv[index+1]:undefined;};
const WEBROOT=option('--web-root') || process.env.SCREENPROMPT_WEB_ROOT || join(ROOT,'web');
const OUT=process.env.SCREENPROMPT_PROOF_OUTPUT || join(ROOT,'artifacts/verification/phase4',option('--suite')==='measure'?'resource-proof':'release-proof');
await mkdir(OUT,{recursive:true});await mkdir(join(OUT,'tmp'),{recursive:true});
process.env.TEMP=process.env.TMP=join(OUT,'tmp');
const playwrightPath=process.env.PLAYWRIGHT_MODULE || join(homedir(),'.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright/index.mjs');
const {chromium}=await import(pathToFileURL(playwrightPath));
const PORT=Number(process.env.SCREENPROMPT_TEST_PORT || 42731); const baseURL=`http://127.0.0.1:${PORT}`;
const suite=option('--suite') || 'release';
const report={suite,startedUtc:new Date().toISOString(),webRoot:WEBROOT,syntheticOnly:true,checks:[],errors:[],requests:[]};
const {PRODUCT_FILES}=await import(pathToFileURL(join(ROOT,'scripts/Serve-Web.mjs')));
report.subject=[];
for(const relative of PRODUCT_FILES){const bytes=await readFile(join(WEBROOT,relative));report.subject.push({path:`web/${relative}`,bytes:bytes.length,sha256:createHash('sha256').update(bytes).digest('hex')});}
for(const relative of ['scripts/Serve-Web.mjs','scripts/Start-Web.ps1','scripts/Stop-Web.ps1']){const bytes=await readFile(join(ROOT,relative));report.subject.push({path:relative,bytes:bytes.length,sha256:createHash('sha256').update(bytes).digest('hex')});}
await makeFixture(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));
let server,browserServer,browser,context,page;
// --all goes on after a failure with a fresh page and the test video, to find every failure in one run. The run still fails.
const keepGoing=process.argv.includes('--all');let failures=0;
async function check(name,action){const started=performance.now();let result;
  try{result=await action();}catch(error){
    if(!keepGoing)throw error;
    failures++;console.log(`FAIL ${name}\n     ${error.stack.split('\n').filter(line=>!/node:internal/.test(line)).slice(0,9).join('\n     ')}`);
    if(page&&!page.isClosed()){console.log(`     status: ${await page.evaluate(()=>document.querySelector('#status')?.textContent).catch(()=>'')}`);const app=new Workspace(page,OUT);await page.goto('about:blank');await page.goto(baseURL);await app.ready();await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));}
    return;
  }
  report.checks.push({name,passed:true,seconds:(performance.now()-started)/1000,result});console.log(`PASS ${name}`);}
async function serverReady(child){
  let output='';child.stdout.on('data',b=>output+=b);child.stderr.on('data',b=>output+=b);
  const until=Date.now()+15000;
  while(Date.now()<until){if(child.exitCode!==null)throw Error(`Server exited: ${output}`);try{const r=await fetch(baseURL+'/__screenprompt_health');if(r.ok){const health=await r.json();if(health.processId!==child.pid)throw Error('Proof port belongs to another process');return;}}catch(error){if(error.message==='Proof port belongs to another process')throw error;}await new Promise(r=>setTimeout(r,100));}
  throw Error(`Server did not start: ${output}`);
}
async function assertReleased(){await page.waitForFunction(()=>window.__synthetic.tracks.every(t=>t.readyState==='ended')&&window.__synthetic.contexts.every(c=>c.state==='closed'),{},{timeout:8000});}
async function buffers(){return page.evaluate(()=>Object.fromEntries(['review-canvas','annotation-canvas'].map(id=>{const canvas=document.getElementById(id);return [id,[canvas.width,canvas.height]];})));}
async function assertEmptyBuffers(){assert.deepEqual(await buffers(),{'review-canvas':[1,1],'annotation-canvas':[1,1]});}
async function assertResetReleased(){
  await assertReleased();
  await page.waitForFunction(()=>document.querySelector('#source-info').textContent==='Ingen video vald.'&&__synthetic.urls.size===0&&__synthetic.animationFrames.size===0&&__synthetic.videoFrames.size===0&&__synthetic.intervals.size===0&&__synthetic.timeouts.size===0&&__synthetic.displayListeners.size===0,{},{timeout:8000});
  await assertEmptyBuffers();
  const resources=await page.evaluate(()=>({liveTracks:__synthetic.tracks.filter(t=>t.readyState!=='ended').length,openContexts:__synthetic.contexts.filter(c=>c.state!=='closed').length,urls:__synthetic.urls.size,animationFrames:__synthetic.animationFrames.size,videoFrames:__synthetic.videoFrames.size,intervals:__synthetic.intervals.size,timeouts:__synthetic.timeouts.size,displayListeners:__synthetic.displayListeners.size,sourceCanvasPreserved:__synthetic.sources.every(({canvas,width,height})=>canvas.width===width&&canvas.height===height)}));
  assert.equal(resources.sourceCanvasPreserved,true,'Cleanup must not resize a synthetic source canvas');await page.evaluate(()=>__synthetic.discardReleased());return resources;
}
async function measureBrowser(name,warmup=15,seconds=60,rootPid=browserServer.process().pid){
  const path=join(OUT,`${name}-processes.json`);console.log(`MEASURE ${name}: ${warmup}s warmup + ${seconds}s samples; whole own browser tree`);
  const child=spawn('powershell',['-NoProfile','-File',join(ROOT,'scripts/Measure-WebProcesses.ps1'),'-RootProcessId',String(rootPid),'-WarmupSeconds',String(warmup),'-SampleSeconds',String(seconds),'-OutputPath',path],{windowsHide:true});
  let output='';child.stdout.on('data',b=>output+=b);child.stderr.on('data',b=>output+=b);await new Promise((resolve,reject)=>{child.on('error',reject);child.on('exit',code=>code===0?resolve():reject(Error(output)));});
  const raw=JSON.parse((await readFile(path,'utf8')).replace(/^\uFEFF/,''));const summary={rootPid:raw.rootPid,cpuPercent:raw.cpuPercent,peakWorkingSetBytes:raw.peakWorkingSetBytes,peakPrivateBytes:raw.peakPrivateBytes,actualSeconds:raw.actualSeconds,processes:raw.processLedger.length};console.log(JSON.stringify({measurement:name,...summary}));return summary;
}
async function rendererMetrics(){const session=await context.newCDPSession(page);await session.send('Performance.enable');const {metrics}=await session.send('Performance.getMetrics');await session.detach();return Object.fromEntries(metrics.filter(m=>['JSHeapUsedSize','JSHeapTotalSize','TaskDuration','Nodes','Documents'].includes(m.name)).map(m=>[m.name,m.value]));}
function zipEntries(bytes){
  const entries=new Map();let offset=0;
  while(bytes.readUInt32LE(offset)===0x04034b50){
    assert.equal(bytes.readUInt16LE(offset+8),0,'Expected STORE ZIP');const size=bytes.readUInt32LE(offset+18),nameLength=bytes.readUInt16LE(offset+26),extra=bytes.readUInt16LE(offset+28);
    const name=bytes.subarray(offset+30,offset+30+nameLength).toString('utf8'),start=offset+30+nameLength+extra;
    const body=bytes.subarray(start,start+size);assert.equal(crc32(body),bytes.readUInt32LE(offset+14),'ZIP CRC mismatch');entries.set(name,body);offset=start+size;
  }
  assert.equal(bytes.readUInt32LE(offset),0x02014b50,'Missing central directory');return entries;
}
try {
  server=spawn(process.execPath,[join(ROOT,'scripts/Serve-Web.mjs'),'--port',String(PORT),'--web-root',WEBROOT],{cwd:ROOT,windowsHide:true,stdio:['ignore','pipe','pipe']});await serverReady(server);
  browserServer=await chromium.launchServer({headless:true,downloadsPath:join(OUT,'downloads')});report.browserPid=browserServer.process().pid;
  browser=await chromium.connect(browserServer.wsEndpoint());report.browserVersion=browser.version();
  context=await browser.newContext({baseURL,acceptDownloads:true,viewport:{width:1440,height:1000}});
  await context.addInitScript(installSyntheticMedia);page=await context.newPage();if(keepGoing)page.setDefaultTimeout(8000);
  page.on('pageerror',error=>report.errors.push(error.message));page.on('request',req=>report.requests.push(req.url()));
  const app=new Workspace(page,OUT);
  if(suite==='measure'||suite==='measure-ui'){
    report.measurements={baseline:await measureBrowser('blank-browser-baseline')};
    await page.goto(baseURL);await app.ready();report.measurements.before=await measureBrowser('app-idle-before');report.measurements.rendererBefore=await rendererMetrics();report.measurements.cycles=[];
    if(suite==='measure'){
    await page.evaluate(()=>{__synthetic.width=1280;__synthetic.height=720;});await app.id('start-recording').click();await page.waitForFunction(()=>!document.querySelector('#stop-recording').disabled);
    const captureMeasurement=measureBrowser('active-capture-720p',15,60);const progressTimer=setInterval(()=>{void app.id('recording-clock').textContent().then(clock=>console.log(`FIVE-MINUTE CAPTURE ${clock}`)).catch(()=>{});},30000);
    try{await page.waitForFunction(()=>__synthetic.frames>100&&__synthetic.tracks.every(t=>t.readyState==='ended')&&!document.querySelector('#start-recording').disabled,{},{timeout:330000});}finally{clearInterval(progressTimer);}
    report.measurements.capture=await captureMeasurement;const sourceInfo=await app.id('source-info').textContent();assert.match(sourceInfo,/Inspelning/,'Automatic duration limit must preserve the completed capture');report.measurements.longCapture={sourceInfo,status:await app.id('status').textContent()};await app.reset();await assertReleased();
    }else{report.measurements.scope='Final UI idle and three work cycles; five-minute engine proof is separate resource-proof/browser-proof.json';}
    for(let cycle=1;cycle<=3;cycle++){
      console.log(`CYCLE ${cycle}/3: import, frame, export, reset`);
      await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));await app.id('capture-frame').click();await app.id('save-annotation').click();
      const active=cycle===1?measureBrowser('active-export',0,6):null;
      await app.export(`cycle-${cycle}.webm`);if(active)report.measurements.active=await active;
      await app.reset();await page.waitForFunction(()=>document.querySelector('#source-info').textContent==='Ingen video vald.'&&window.__synthetic.urls.size===0&&window.__synthetic.animationFrames.size===0&&window.__synthetic.videoFrames.size===0&&window.__synthetic.intervals.size===0);
      const resources=await assertResetReleased();report.measurements.cycles.push({cycle,renderer:await rendererMetrics(),resources});
    }
    [report.measurements.after,report.measurements.staticServer]=await Promise.all([measureBrowser('app-idle-after'),measureBrowser('static-server-idle',15,60,server.pid)]);report.measurements.rendererAfter=await rendererMetrics();report.passed=true;
  }else if(suite==='review'){
    // The checks with a page of their own, to run beside the others.
    await wayChecks({check,context,Workspace,ROOT,OUT,baseURL,errors:report.errors});
    await reviewChecks({check,context,Workspace,ROOT,OUT,baseURL,errors:report.errors});
    assert.deepEqual(report.errors,[],'Uncaught application errors');assert.equal(failures,0,`${failures} checks failed`);report.passed=true;
  }else{
  await page.goto(baseURL);await app.ready();
  await check('initial empty review and annotation buffers are 1x1',async()=>{await assertEmptyBuffers();return buffers();});
  await check('local static boundary and headers',async()=>{
    for(const url of ['/AGENTS.md','/.git/config','/../README.md','/web/tests/browser-proof.mjs','/%2e%2e/README.md'])assert.equal((await fetch(baseURL+url)).status,404,url);
    const response=await fetch(baseURL);assert.ok(response.headers.get('content-security-policy')?.includes("connect-src 'none'"));
  });
  await check('the theme is set while the cache is still starting',async()=>{
    const slow=await context.newPage();try{await slow.addInitScript(()=>{const open=navigator.storage.getDirectory.bind(navigator.storage);navigator.storage.getDirectory=async()=>{await new Promise(done=>setTimeout(done,2500));return open();};});await slow.emulateMedia({colorScheme:'dark'});await slow.goto(baseURL,{waitUntil:'commit'});await slow.waitForFunction(()=>document.documentElement.dataset.theme==='dark',{},{timeout:1500});}finally{await slow.close();}
  });
  await check('theme persistence, system preference and keyboard focus',async()=>{
    assert.equal(await app.id('copy-prompt').isDisabled(),true,'Empty prompt cannot report a successful copy');
    await app.id('theme').selectOption('system');await page.emulateMedia({colorScheme:'dark'});await page.waitForFunction(()=>document.documentElement.dataset.theme==='dark');await page.emulateMedia({colorScheme:'light'});await page.waitForFunction(()=>document.documentElement.dataset.theme==='light');
    await app.id('theme').selectOption('dark');await page.emulateMedia({colorScheme:'light'});await page.reload();await app.ready();assert.equal(await app.id('theme').inputValue(),'dark');assert.equal(await page.locator('html').getAttribute('data-theme'),'dark');
    await page.screenshot({path:join(OUT,'dark-desktop.png'),fullPage:true});
    await app.id('theme').selectOption('light');await page.screenshot({path:join(OUT,'light-desktop.png'),fullPage:true});
    await app.id('theme').focus();await page.keyboard.press('Tab');assert.notEqual(await page.evaluate(()=>document.activeElement.tagName),'BODY');
    for(const [width,height] of [[390,844],[820,1180],[1440,1000]]){
      await page.setViewportSize({width,height});
      for(const [stop,main] of [['review','to-handoff'],['handoff','copy-prompt'],['record','start-recording']]){
        await app.go(stop);
        const place=await page.evaluate(id=>{const box=document.getElementById(id).getBoundingClientRect();return {wide:Math.max(0,document.documentElement.scrollWidth-innerWidth),inside:box.width>0&&box.left>=0&&box.right<=innerWidth&&box.bottom<=innerHeight,hit:document.elementFromPoint(box.left+box.width/2,box.top+box.height/2)?.closest('button')?.id};},main);
        assert.deepEqual(place,{wide:0,inside:true,hit:main},`${stop} at ${width} x ${height}: the next step is always in reach`);
      }
      await page.screenshot({path:join(OUT,`light-${width}.png`),fullPage:true});
    }
  });
  await check('the fixed foot never covers the line being typed',async()=>{
    // Typing keeps the caret above the foot only while scroll-padding is at least as tall as the foot.
    const caretUnderRow=view=>view.evaluate(()=>{
      const field=document.querySelector('#prompt-draft'),row=document.querySelector('.fot').getBoundingClientRect(),box=field.getBoundingClientRect(),style=getComputedStyle(field);
      const line=box.top+field.clientTop+parseFloat(style.paddingTop)+field.value.split('\n').length*parseFloat(style.lineHeight)-field.scrollTop;
      return {caret:Math.round(Math.max(0,Math.min(line,box.bottom)-row.top)),wide:Math.max(0,document.documentElement.scrollWidth-innerWidth)};
    });
    for(const hasTouch of [false,true]){
      const other=await browser.newContext({baseURL,hasTouch});
      try{
        const view=await other.newPage();view.on('pageerror',error=>report.errors.push(error.message));
        for(const [width,height] of [[961,620],[961,700],[1024,768],[1100,700],[1101,700],[1366,768]]){
          await view.setViewportSize({width,height});await view.goto(baseURL);await view.locator('#start-recording').waitFor();
          assert.equal(await view.evaluate(()=>matchMedia('(pointer:coarse)').matches),hasTouch);
          await view.locator('[data-stop=handoff] button').click();await view.locator('#prompt-draft').focus();for(let line=1;line<=14;line++){await view.keyboard.type(`rad ${line}`);await view.keyboard.press('Enter');}
          assert.deepEqual(await caretUnderRow(view),{caret:0,wide:0},`${width} x ${height}, ${hasTouch?'touch':'mouse'}`);
        }
      }finally{await other.close();}
    }
  });
  await check('capture denial releases devices',async()=>{
    await page.evaluate(()=>window.__synthetic.denial='microphone');await app.id('start-recording').click();await page.waitForFunction(()=>document.querySelector('#status').textContent.match(/nek|fel|microphone|mikrofon/i));await assertReleased();await page.evaluate(()=>window.__synthetic.denial='');
  });
  await check('external display ended aborts pending microphone and stops late audio',async()=>{
    const starts=await page.evaluate(()=>{__synthetic.delayMicrophone=true;return __synthetic.recorderStarts;});
    try{
      await app.id('start-recording').click();await page.waitForFunction(()=>typeof __synthetic.releaseMicrophone==='function');
      const started=performance.now();await page.evaluate(()=>__synthetic.endDisplay());
      await page.waitForFunction(()=>!document.querySelector('#start-recording').disabled&&document.querySelector('#status').textContent.includes('Jobbet avbröts'),{},{timeout:1000});
      const abortMilliseconds=performance.now()-started;
      assert.equal(await app.id('export-video').isDisabled(),true);assert.equal(await app.id('stop-recording').isDisabled(),true);
      await page.evaluate(()=>__synthetic.releaseMicrophone());await page.waitForFunction(()=>__synthetic.microphoneTrack?.readyState==='ended');
      assert.equal(await page.evaluate(()=>__synthetic.recorderStarts),starts,'An ended startup must never start a native recorder');
      return {abortMilliseconds,resources:await assertResetReleased()};
    }finally{await page.evaluate(()=>{__synthetic.delayMicrophone=false;__synthetic.releaseMicrophone?.();__synthetic.releaseMicrophone=null;});}
  });
  await check('cancelled playback and cache startup release late results before the next capture',async()=>{
    const scenarios=[];
    for(const stage of ['play','sink']){
      const starts=await page.evaluate(async stage=>{
        const hold=window.__startupHold={stage,ready:false,settled:false};
        if(stage==='play'){
          const play=HTMLMediaElement.prototype.play;
          HTMLMediaElement.prototype.play=function(...args){
            if(!this.id&&this.srcObject&&!hold.used){
              hold.used=true;hold.video=this;
              return play.apply(this,args).then(()=>new Promise(resolve=>{hold.ready=true;hold.release=resolve;})).finally(()=>{hold.settled=true;});
            }
            return play.apply(this,args);
          };
          hold.restore=()=>{HTMLMediaElement.prototype.play=play;};
        }else{
          const {TemporaryStore}=await import('/lib/storage.mjs'),create=TemporaryStore.prototype.createSink;
          TemporaryStore.prototype.createSink=async function(...args){
            if(!hold.used){
              hold.used=true;hold.store=this;hold.sink=await create.apply(this,args);
              await new Promise(resolve=>{hold.ready=true;hold.release=resolve;});hold.settled=true;return hold.sink;
            }
            return create.apply(this,args);
          };
          hold.restore=()=>{TemporaryStore.prototype.createSink=create;};
        }
        return __synthetic.recorderStarts;
      },stage);
      try{
        await app.id('start-recording').click();await page.waitForFunction(()=>__startupHold.ready);
        const started=performance.now();
        if(stage==='play')await app.id('cancel-job').click();else await page.evaluate(()=>__synthetic.endDisplay());
        await page.waitForFunction(()=>!document.querySelector('#start-recording').disabled&&document.querySelector('#status').textContent.includes('Jobbet avbröts'),{},{timeout:1000});
        const abortMilliseconds=performance.now()-started;
        assert.equal(await page.evaluate(()=>__startupHold.settled),false,'Startup must return before the held browser operation settles');
        await assertReleased();await page.evaluate(()=>__startupHold.release());
        await page.waitForFunction(()=>__startupHold.settled&&(__startupHold.stage==='play'?__startupHold.video.paused&&__startupHold.video.srcObject===null:__startupHold.sink.state==='aborted'&&__startupHold.store.sinks.size===0));
        assert.equal(await page.evaluate(()=>__synthetic.recorderStarts),starts,'Cancelled startup must never start a recorder');
        if(stage==='sink'){
          const cache=await page.evaluate(async()=>{
            const {sink,store}=__startupHold;
            const available=await navigator.locks.request(`screenprompt-temporary-v1:${sink.name}`,{ifAvailable:true,mode:'exclusive'},lock=>Boolean(lock));
            let fileExists=false;try{await store.dir.getFileHandle(sink.name);fileExists=true;}catch(error){if(error.name!=='NotFoundError')throw error;}
            return {mode:store.mode,available,fileExists};
          });
          assert.equal(cache.mode,'OPFS');assert.equal(cache.available,true);assert.equal(cache.fileExists,false);
          scenarios.push({stage,abortMilliseconds,cache,resources:await assertResetReleased()});
        }else scenarios.push({stage,abortMilliseconds,resources:await assertResetReleased()});
      }finally{await page.evaluate(()=>{__startupHold.restore();__startupHold.release?.();});}
    }
    return {scenarios,nextJob:'The following external-stop and mixed-audio capture checks must complete'};
  });
  await check('external display ended completes native recording with decodable final packets',async()=>{
    await page.evaluate(()=>{__synthetic.width=1600;__synthetic.height=900;__synthetic.forceNormalization=true;});
    await app.id('start-recording').click();await page.waitForFunction(()=>!document.querySelector('#stop-recording').disabled);
    await page.waitForFunction(()=>Number(document.querySelector('#recording-clock').textContent.split(':')[1])>=3);
    await page.evaluate(()=>__synthetic.endDisplay());await page.waitForFunction(()=>!document.querySelector('#export-video').disabled&&!document.querySelector('#start-recording').disabled);
    await assertReleased();assert.match(await app.id('source-info').textContent(),/Inspelning/);assert.equal(await app.failed(),false);
    const normalization=await page.evaluate(()=>__synthetic.canvases.filter(canvas=>!__synthetic.sources.some(source=>source.canvas===canvas)).map(canvas=>[canvas.width,canvas.height]));
    assert.deepEqual(normalization,[[1,1]],'Only the app normalization buffer must shrink after native capture');
    assert.equal(await page.evaluate(()=>__synthetic.displayListeners.size),0);
    const file=await app.export('external-ended-native.webm'),metadata=probe(file),pixels=frame(file,.5);
    assert.ok((await readFile(file)).length>0);assert.ok(Number(metadata.format.duration)>1);assert.ok(metadata.streams.some(s=>s.codec_type==='audio'));assert.ok(pixels.some(value=>value>40),'Completed native recording must contain decoded source pixels');
    await app.reset();const resources=await assertResetReleased();await page.evaluate(()=>{delete __synthetic.width;delete __synthetic.height;delete __synthetic.forceNormalization;});
    return {duration:metadata.format.duration,bytes:(await readFile(file)).length,normalization,resources};
  });
  await check('native capture with mixed synthetic audio then own-file reimport',async()=>{
    await page.evaluate(()=>{const create=URL.createObjectURL;window.__objectSizes=new Map();window.__restoreObjectUrl=()=>{URL.createObjectURL=create;};URL.createObjectURL=function(object){const url=create.call(URL,object);window.__objectSizes.set(url,object.size);return url;};});
    await app.id('start-recording').click();await page.waitForFunction(()=>!document.querySelector('#stop-recording').disabled);await page.waitForFunction(()=>{const [minutes,seconds]=document.querySelector('#recording-clock').textContent.split(':').map(Number);return minutes*60+seconds>=3;});await app.id('stop-recording').click();await page.waitForFunction(()=>!document.querySelector('#export-video').disabled);await assertReleased();
    const file=await app.export('native-capture.webm');const metadata=probe(file);assert.ok(metadata.streams.some(s=>s.codec_type==='audio'));assert.ok(Number(metadata.format.duration)>2);const tones=audioTones(file,[440,880]);assert.ok(tones[440]>.03&&tones[880]>.03,'Native mix lost one requested audio source');
    const sourceSize=await page.evaluate(()=>{const size=window.__objectSizes.get(document.querySelector('#source-video').src);window.__restoreObjectUrl();return size;});assert.ok(sourceSize>0,'The proof must know the source size');const originalDownload=page.waitForEvent('download',{timeout:10000});await app.id('download-original').click();const original=await originalDownload;assert.equal(await original.failure(),null);assert.match(original.suggestedFilename(),/^ScreenPrompt-original-\d+\.(webm|mp4)$/);
    const originalPath=join(OUT,'native-original.'+original.suggestedFilename().split('.').pop());await original.saveAs(originalPath);const originalMeta=probe(originalPath);assert.ok(Number(originalMeta.format.duration)>2,'The original must be the whole recording');assert.ok(originalMeta.streams.some(s=>s.codec_type==='audio'),'The original keeps its audio');
    assert.equal((await readFile(originalPath)).length,sourceSize,'The original must be the source file byte for byte in size');
    await app.import(file);return {duration:metadata.format.duration,bytes:(await readFile(file)).length,tones,original:{name:original.suggestedFilename(),bytes:sourceSize}};
  });
  await check('recording markers from button and M key become openable review times and bulk images that playback interrupts',async()=>{
    const elapsed=()=>page.evaluate(()=>{const [m,s]=document.querySelector('#recording-clock').textContent.split(':').map(Number);return m*60+s;});
    assert.equal(await app.id('mark-time').isDisabled(),true,'Marking must be off outside recording');
    await app.id('start-recording').click();await page.waitForFunction(()=>!document.querySelector('#mark-time').disabled);
    await page.waitForFunction(()=>Number(document.querySelector('#recording-clock').textContent.split(':')[1])>=1);await app.id('mark-time').click();
    await page.waitForFunction(()=>Number(document.querySelector('#recording-clock').textContent.split(':')[1])>=2);await page.locator('body').press('m');
    await page.waitForFunction(()=>Number(document.querySelector('#recording-clock').textContent.split(':')[1])>=3);assert.match(await app.id('status').textContent(),/Tidpunkt 2 markerad/);
    await app.id('stop-recording').click();await page.waitForFunction(()=>!document.querySelector('#export-video').disabled);await assertReleased();
    assert.equal(await app.step(),'review','A finished recording opens in Granska');assert.equal(await app.id('marker-count').textContent(),'2 / 24');
    const labels=await app.markers();assert.equal(labels.length,2);
    const times=labels.map(label=>Number(label.match(/([\d,]+) s$/)[1].replace(',','.')));assert.ok(times[0]>=.9&&times[0]<times[1]&&times[1]<=await page.evaluate(()=>Number(document.querySelector('#seek').max)),JSON.stringify(times));
    await app.marker(2);assert.match(await app.id('marker-open').getAttribute('aria-label'),/^Öppna bild vid tidpunkt 2, /);await app.id('marker-open').click();await app.id('annotation-view').waitFor({state:'visible'});
    assert.ok(Math.abs(await page.evaluate(()=>Number(document.querySelector('#seek').value))-times[1])<.06,'Opening a marker must seek to its time');
    await app.id('save-annotation').click();await app.id('annotation-view').waitFor({state:'hidden'});assert.match(await app.id('image-list').textContent(),/Bild 1/);
    await page.evaluate(()=>{const original=HTMLCanvasElement.prototype.toBlob;window.__heldBlobs=[];window.__releaseBlobs=()=>{HTMLCanvasElement.prototype.toBlob=original;for(const run of window.__heldBlobs.splice(0))run();};HTMLCanvasElement.prototype.toBlob=function(...args){window.__heldBlobs.push(()=>original.apply(this,args));};});
    await app.id('capture-markers').click();await page.waitForFunction(()=>window.__heldBlobs.length===2);assert.equal(await app.id('open-edits').isDisabled(),true,'Opening an edits file must wait for the image series');await page.evaluate(()=>{window.__seeks=0;document.querySelector('#source-video').addEventListener('seeking',()=>window.__seeks++);});
    await app.id('play-pause').click();await page.waitForFunction(()=>!document.querySelector('#source-video').paused);await page.evaluate(()=>window.__releaseBlobs());
    await page.waitForFunction(()=>/Serien avbröts efter 1 av 2/.test(document.querySelector('#status').textContent),{},{timeout:10000}).catch(async()=>{throw Error(`Playback did not stop the series: ${await app.id('status').textContent()}`);});
    assert.equal(await app.id('open-edits').isDisabled(),false,'Opening an edits file is possible again after the series');
    assert.equal(await app.id('image-count').textContent(),'2 / 12');assert.equal(await page.evaluate(()=>window.__seeks),0,'Playback started during encoding must stop the series before its next seek');await app.id('play-pause').click();
    await app.marker(1);await app.button('Ta bort tidpunkt 1').click();assert.equal(await app.id('marker-count').textContent(),'1 / 24');
    await app.id('capture-markers').click();await page.waitForFunction(()=>document.querySelector('#image-count').textContent==='3 / 12',{},{timeout:10000}).catch(async()=>{throw Error(`Bulk capture did not add an image: ${await app.id('status').textContent()}`);});
    assert.match(await app.id('image-list').textContent(),/Bild 3/);assert.ok(Math.abs(await page.evaluate(()=>Number(document.querySelector('#seek').value))-times[1])<.06,'Bulk capture must use the marker time');
    const displays=()=>page.evaluate(()=>__synthetic.calls.filter(call=>call.api==='display').length),before=await displays();
    const start=()=>app.id('start-recording').click(),recordQuestion=await app.asked(false,start);
    assert.equal(recordQuestion.length,1);assert.match(recordQuestion[0],/^Ersätta den öppna videon med en ny inspelning\? Inspelningen är inte nedladdad och försvinner\./,'Starta inspelning asks before a new recording replaces a video with work');assert.equal(await app.id('status').textContent(),'Den öppna videon är kvar.');assert.equal(await displays(),before,'No keeps the picker closed');
    await app.number('cut-start',.2);await app.number('cut-end',.5);await app.id('add-cut').click();
    // The browser opens the picker only about 5 s after a click. Yes is a click of its own, so a slow answer still opens it.
    await page.evaluate(()=>{const devices=navigator.mediaDevices,own=Object.getOwnPropertyDescriptor(devices,'getDisplayMedia'),get=devices.getDisplayMedia;Object.defineProperty(devices,'getDisplayMedia',{configurable:true,value(...args){window.__pickerActive=navigator.userActivation.isActive;if(own)Object.defineProperty(devices,'getDisplayMedia',own);else delete devices.getDisplayMedia;return get.apply(devices,args);}});});
    await start();await page.waitForFunction(()=>document.querySelector('#question').open);await page.waitForTimeout(6000);assert.equal(await displays(),before,'The picker waits for the answer');
    await page.locator('#question-go').click();await page.waitForFunction(()=>!document.querySelector('#stop-recording').disabled);assert.equal(await displays(),before+1);assert.equal(await page.evaluate(()=>window.__pickerActive),true,'The yes is the click that opens the picker');
    await page.waitForFunction(()=>Number(document.querySelector('#recording-clock').textContent.split(':')[1])>=1);await app.id('stop-recording').click();await page.waitForFunction(()=>!document.querySelector('#export-video').disabled);await assertReleased();assert.equal(await app.id('marker-count').textContent(),'0 / 24','The new recording replaced the marked video');
    await app.reset();const resources=await assertResetReleased();assert.equal(await app.id('marker-count').textContent(),'0 / 24');
    return {times,resources};
  });  if(suite!=='capture'){
    await check('import fixture and cancelled export retains source',async()=>{
      await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));await app.id('export-video').click();await app.id('cancel-job').click();await page.waitForFunction(()=>!document.querySelector('#export-video').disabled);assert.ok((await app.id('source-info').textContent()).length>0);
    });
    await check('mouse drags fill their own crop and cover fields; crop exports only the chosen region, maps covers into it and crops new images',async()=>{
      const fixture=join(ROOT,'artifacts/verification/phase4/three-segments.mp4');await app.import(fixture);
      await app.tab('crop');
      await app.id('crop-drag').check();await app.id('review-canvas').scrollIntoViewIfNeeded();const box=await page.evaluate(()=>{const c=document.querySelector('#review-canvas'),b=c.getBoundingClientRect(),s=Math.min(b.width/c.width,b.height/c.height),w=c.width*s,h=c.height*s;return {x:b.left+(b.width-w)/2,y:b.top+(b.height-h)/2,width:w,height:h};});assert.equal(await page.evaluate(({x,y})=>document.elementFromPoint(x,y)?.id,{x:box.x+box.width*.2,y:box.y+box.height*.3}),'review-canvas','The review canvas must receive the drag');await page.mouse.move(box.x+box.width*.2,box.y+box.height*.3);await page.mouse.down();await page.mouse.move(box.x+box.width*.7,box.y+box.height*.8,{steps:4});await page.mouse.up();
      const dragged=Object.fromEntries(await Promise.all(['x','y','width','height'].map(async k=>[k,Number(await app.id(`crop-${k}`).inputValue())])));
      for(const [k,v] of Object.entries({x:.2,y:.3,width:.5,height:.5}))assert.ok(Math.abs(dragged[k]-v)<.02,`Mouse drag must fill crop-${k}: ${dragged[k]}`);assert.equal(await app.id('cover-x').inputValue(),'0.1','Crop drag must not fill the cover fields');
      for(const [id,value] of Object.entries({'crop-x':0,'crop-y':0,'crop-width':0.5,'crop-height':0.5}))await app.number(id,value);await app.id('apply-crop').click();
      assert.match(await app.id('crop-info').textContent(),/640 × 360/);
      await app.tab('cover');
      await app.id('review-canvas').scrollIntoViewIfNeeded();const area=await page.evaluate(()=>{const c=document.querySelector('#review-canvas'),b=c.getBoundingClientRect(),s=Math.min(b.width/c.width,b.height/c.height),w=c.width*s,h=c.height*s;return {x:b.left+(b.width-w)/2,y:b.top+(b.height-h)/2,width:w,height:h};});await page.mouse.move(area.x+area.width*.6,area.y+area.height*.6);await page.mouse.down();await page.mouse.move(area.x+area.width*.9,area.y+area.height*.85,{steps:4});await page.mouse.up();
      const coverDrag=Object.fromEntries(await Promise.all(['x','y','width','height'].map(async k=>[k,Number(await app.id(`cover-${k}`).inputValue())])));for(const [k,v] of Object.entries({x:.6,y:.6,width:.3,height:.25}))assert.ok(Math.abs(coverDrag[k]-v)<.02,`Mouse drag must fill cover-${k}: ${coverDrag[k]}`);assert.equal(await app.id('crop-x').inputValue(),'0','Cover drag must not change the crop fields');
      for(const [id,value] of Object.entries({'cover-start':0,'cover-end':6,'cover-x':0.1,'cover-y':0.1,'cover-width':0.2,'cover-height':0.2}))await app.number(id,value);await app.id('add-cover').click();
      const preview=await page.evaluate(()=>{const c=document.querySelector('#review-canvas'),x=c.getContext('2d'),at=(u,v)=>[...x.getImageData(Math.floor(u*c.width),Math.floor(v*c.height),1,1).data];return {width:c.width,height:c.height,inside:at(.4,.4),outside:at(.75,.75)};});
      assert.deepEqual([preview.width,preview.height],[1280,720],'Review keeps the whole frame');assert.ok(preview.outside[0]<preview.inside[0]-60,`Area outside the crop must be dimmed: ${preview.outside} vs ${preview.inside}`);
      await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});
      assert.deepEqual(await page.evaluate(()=>[document.querySelector('#annotation-canvas').width,document.querySelector('#annotation-canvas').height]),[640,360],'A new image uses the cropped region');
      await app.id('close-annotation').click();await app.id('annotation-view').waitFor({state:'hidden'});
      const file=await app.export('cropped-video.webm'),video=probe(file).streams.find(s=>s.codec_type==='video');
      assert.deepEqual([video.width,video.height],[640,360],'Cropped export size');
      const bytes=frame(file,.5),pixel=(u,v)=>{const offset=(Math.floor(v*180)*320+Math.floor(u*320))*3;return [...bytes.subarray(offset,offset+3)];};
      const covered=pixel(.4,.4),open=pixel(.8,.8),corner=pixel(.1,.1);
      assert.ok(covered.every(v=>v<16),`Cover mapped into the crop must be black: ${covered}`);
      for(const value of [open,corner])assert.ok(Math.max(...value)>120,`Uncovered crop pixels must keep the source colour: ${value}`);
      await app.import(fixture);assert.match(await app.id('crop-info').textContent(),/Hela bilden/);
      return {exported:[video.width,video.height],covered,open,corner,preview};
    });
    await check('step buttons move the playhead and Nu buttons fill start and end fields from it',async()=>{
      await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));
      await page.evaluate(()=>{const s=document.querySelector('#seek');s.value='2.5';s.dispatchEvent(new Event('input'));});await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-2.5)<.05&&document.querySelector('#source-video').paused);
      const at=()=>page.evaluate(()=>document.querySelector('#source-video').currentTime);await app.id('step-forward').click();await app.id('step-forward').click();await app.id('step-back').click();await page.waitForFunction(()=>!document.querySelector('#source-video').seeking);
      assert.ok(Math.abs(await at()-2.6)<.02,`Two steps forward and one back must land at 2,6 s: ${await at()}`);assert.match(await app.id('timecode').textContent(),/^2,6\d \/ /);
      const expected=await page.evaluate(()=>String(Math.floor(document.querySelector('#source-video').currentTime*1000+1e-9)/1000));
      await app.button('Nu: Behåll till').click();await app.button('Nu: Ta bort från').click();
      await app.button('Nu: Övertäckning från').click();
      const values=await page.evaluate(()=>Object.fromEntries(['trim-start','trim-end','cut-start','cut-end','cover-start'].map(id=>[id,document.querySelector(`#${id}`).value])));
      assert.equal(values['trim-end'],expected);assert.equal(values['cut-start'],expected);assert.equal(values['cover-start'],expected);assert.equal(values['trim-start'],'0','Only the chosen field changes');
      assert.match(await app.id('status').textContent(),/^Övertäckning från är satt till \d+(,\d+)? s\.$/);
      await app.id('apply-trim').click();assert.doesNotMatch(await app.id('status').textContent(),/Ange ett intervall/,'The filled end time must be accepted');
      assert.equal(await app.button('−0,1 s bakåt').count(),1);assert.equal(await app.button('+0,1 s framåt').count(),1);
      const end=await page.evaluate(async()=>{const v=document.querySelector('#source-video');v.currentTime=v.duration;await new Promise(resolve=>v.addEventListener('seeked',resolve,{once:true}));return v.currentTime;});await app.id('step-forward').click();await page.waitForFunction(()=>!document.querySelector('#source-video').seeking);assert.ok(await at()>=end-1e-6,`+0,1 s at the end must not move back: ${end} → ${await at()}`);
      await page.evaluate(()=>{document.querySelector('#play-pause').click();document.querySelector('#step-back').click();});await page.waitForTimeout(700);assert.equal(await page.evaluate(()=>document.querySelector('#source-video').paused),true,'A step during the Play pre-seek must leave the video paused');assert.equal(await app.id('play-label').textContent(),'Spela');
      await page.evaluate(()=>{document.querySelector('#play-pause').click();document.querySelector('#step-forward').click();});await page.waitForTimeout(700);assert.equal(await page.evaluate(()=>document.querySelector('#source-video').paused),true,'A step during play() must leave the video paused');assert.equal(await app.id('play-label').textContent(),'Spela','A step during play() must leave the Play button');assert.doesNotMatch(await app.id('status').textContent(),/Jobbet avbröts/,'A step during play() is not a failed job');
      await app.number('cut-start',1);await app.number('cut-end',1.5);await app.id('add-cut').click();await page.evaluate(()=>{const s=document.querySelector('#seek');s.value='0.6';s.dispatchEvent(new Event('input'));});await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-.6)<.05&&!document.querySelector('#source-video').seeking);
      await page.evaluate(()=>{const {play,pause}=HTMLMediaElement.prototype;window.__holdPlay=false;window.__heldPlay=false;window.__rejectPlay=null;window.__restoreMedia=()=>Object.assign(HTMLMediaElement.prototype,{play,pause});HTMLMediaElement.prototype.play=function(){if(!window.__holdPlay)return play.call(this);window.__heldPlay=true;return new Promise((_,reject)=>{window.__rejectPlay=()=>reject(new DOMException('The play() request was interrupted by a call to pause().','AbortError'));});};HTMLMediaElement.prototype.pause=function(){window.__rejectPlay?.();window.__rejectPlay=null;return pause.call(this);};});
      await app.id('status').evaluate(node=>{node.textContent='';});await app.id('play-pause').click();await page.waitForFunction(()=>!document.querySelector('#source-video').paused);await page.evaluate(()=>{window.__holdPlay=true;});
      await page.waitForFunction(()=>window.__heldPlay,{},{timeout:10000});await app.id('step-forward').click();await page.waitForTimeout(300);await page.evaluate(()=>window.__restoreMedia());
      assert.doesNotMatch(await app.id('status').textContent(),/Jobbet avbröts/,'A step while playback waits after a cut is not a failed job');assert.equal(await app.id('play-label').textContent(),'Spela');
      return {expected,values};
    });
    await check('Markera and the M key mark the playhead of an imported video, skip near repeats and feed the image series',async()=>{
      await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));assert.equal(await app.id('marker-count').textContent(),'0 / 24');
      const seek=async time=>{await page.evaluate(t=>{const s=document.querySelector('#seek');s.value=String(t);s.dispatchEvent(new Event('input'));},time);await page.waitForFunction(t=>Math.abs(document.querySelector('#source-video').currentTime-t)<.05&&!document.querySelector('#source-video').seeking,time);};
      const key=async()=>{await page.evaluate(()=>document.activeElement?.blur());await page.keyboard.press('m');};
      await seek(1);await app.button('Markera tidpunkt vid spelhuvudet').click();assert.equal(await app.id('marker-count').textContent(),'1 / 24');assert.equal(await app.id('status').textContent(),'Tidpunkt 1 markerad vid 1,00 s.');
      await seek(1.1);await key();assert.equal(await app.id('marker-count').textContent(),'1 / 24');assert.equal(await app.id('status').textContent(),'Det finns redan en tidpunkt inom 0,25 s.');
      await seek(2.5);await app.id('trim-start').focus();await page.keyboard.press('m');assert.equal(await app.id('marker-count').textContent(),'1 / 24','M in a field is typing, not marking');
      await key();assert.equal(await app.id('marker-count').textContent(),'2 / 24');assert.equal(await app.id('status').textContent(),'Tidpunkt 2 markerad vid 2,50 s.');assert.match(await app.id('marker-list').textContent(),/2,50 s/);
      const spans=()=>app.markers(),focused=()=>page.evaluate(()=>document.activeElement?.getAttribute('aria-label'));
      await seek(4);await app.id('play-pause').click();await page.waitForFunction(()=>!document.querySelector('#source-video').paused);await app.marker(1);await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-1)<.05&&!document.querySelector('#source-video').seeking);assert.equal(await page.evaluate(()=>document.querySelector('#source-video').paused),true);assert.equal(await app.id('status').textContent(),'Spelhuvudet står vid tidpunkt 1, 1,00 s.');
      await seek(4);await app.button('Gå till tidpunkt 1, 1,00 s').click();await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-1)<.05&&!document.querySelector('#source-video').seeking);
      await seek(1.6);await app.button('Flytta hit: tidpunkt 1 till spelhuvudet').click();assert.deepEqual(await spans(),['Tidpunkt 1: 1,60 s','Tidpunkt 2: 2,50 s']);assert.equal(await app.id('status').textContent(),'Tidpunkt 1 flyttad till 1,60 s.');assert.equal(await focused(),'Flytta hit: tidpunkt 1 till spelhuvudet','Focus stays on the moved marker');
      await seek(2.4);await app.button('Flytta hit: tidpunkt 1 till spelhuvudet').click();assert.deepEqual(await spans(),['Tidpunkt 1: 1,60 s','Tidpunkt 2: 2,50 s'],'A move within 0.25 s of another marker changes nothing');assert.equal(await app.id('status').textContent(),'Det finns redan en tidpunkt inom 0,25 s.');
      await seek(3);await app.button('Flytta hit: tidpunkt 1 till spelhuvudet').click();assert.deepEqual(await spans(),['Tidpunkt 1: 2,50 s','Tidpunkt 2: 3,00 s'],'A moved marker takes its place in time order');assert.equal(await app.id('status').textContent(),'Tidpunkt 2 flyttad till 3,00 s.');assert.equal(await focused(),'Flytta hit: tidpunkt 2 till spelhuvudet');
      await seek(1);await app.button('Flytta hit: tidpunkt 2 till spelhuvudet').click();assert.deepEqual(await spans(),['Tidpunkt 1: 1,00 s','Tidpunkt 2: 2,50 s']);await seek(2.5);
      const removed='Tidpunkt 1 togs bort. Tryck på Ångra eller Ctrl+Z om det var fel.';assert.equal(await app.id('undo-remove').isHidden(),true);
      await app.marker(1);await app.button('Ta bort tidpunkt 1').click();assert.deepEqual(await spans(),['Tidpunkt 1: 2,50 s']);assert.equal(await app.id('status').textContent(),removed);assert.equal(await focused(),'Ångra borttagning av tidpunkt 1','Focus moves to Ångra after a removal');
      await app.id('undo-remove').click();assert.deepEqual(await spans(),['Tidpunkt 1: 1,00 s','Tidpunkt 2: 2,50 s']);assert.equal(await app.id('status').textContent(),'Tidpunkt 1 är tillbaka.');assert.equal(await app.id('undo-remove').isHidden(),true);assert.equal(await focused(),'Tidpunkt 1: 1,00 s, ingen bild än','Focus moves to the restored marker');
      await app.marker(2);await app.button('Ta bort tidpunkt 2').click();await app.id('trim-start').focus();await page.keyboard.press('Control+z');assert.deepEqual(await spans(),['Tidpunkt 1: 1,00 s'],'Ctrl+Z in a field is left to the field');
      await page.evaluate(()=>document.activeElement?.blur());await page.keyboard.press('Control+z');assert.deepEqual(await spans(),['Tidpunkt 1: 1,00 s','Tidpunkt 2: 2,50 s'],'Ctrl+Z outside a field undoes the removal');assert.equal(await app.id('status').textContent(),'Tidpunkt 2 är tillbaka.');
      await app.marker(2);await app.button('Ta bort tidpunkt 2').click();assert.equal(await app.id('undo-remove').isHidden(),false);await key();assert.deepEqual(await spans(),['Tidpunkt 1: 1,00 s','Tidpunkt 2: 2,50 s']);assert.equal(await app.id('undo-remove').isHidden(),true,'Another change ends the undo');
      await app.id('play-pause').click();await page.waitForFunction(()=>document.querySelector('#source-video').currentTime>3.2);await key();await app.id('play-pause').click();assert.equal(await app.id('marker-count').textContent(),'3 / 24','M marks during playback');assert.match(await app.id('status').textContent(),/^Tidpunkt 3 markerad vid 3,\d\d s\.$/);
      await seek(4.5);await app.id('seek').focus();await page.keyboard.press('m');assert.equal(await app.id('marker-count').textContent(),'4 / 24','M marks with focus on the time slider');assert.equal(await app.id('status').textContent(),'Tidpunkt 4 markerad vid 4,50 s.');
      await seek(5.2);await app.id('mark-playhead').focus();await page.keyboard.press('m');assert.equal(await app.id('marker-count').textContent(),'5 / 24','M marks with focus on the Markera button');
      await seek(.4);const audio=await app.id('export-audio').isChecked();await app.id('export-audio').focus();await page.keyboard.press('m');assert.equal(await app.id('marker-count').textContent(),'6 / 24','M marks with focus on a checkbox');assert.equal(await app.id('export-audio').isChecked(),audio);
      const draft=await app.id('prompt-draft').inputValue();await app.id('prompt-draft').focus();await page.keyboard.press('m');assert.equal(await app.id('marker-count').textContent(),'6 / 24','M in the prompt draft is typing');await page.keyboard.press('Backspace');assert.equal(await app.id('prompt-draft').inputValue(),draft);
      await app.go('review');await seek(2);const opening=await page.evaluate(()=>{document.querySelector('#capture-frame').click();const disabled=document.querySelector('#mark-playhead').disabled;document.dispatchEvent(new KeyboardEvent('keydown',{key:'m',bubbles:true,cancelable:true}));return {disabled,count:document.querySelector('#marker-count').textContent};});
      assert.deepEqual(opening,{disabled:true,count:'6 / 24'},'Ta bild turns Markera off and M does not mark while the image opens');
      await page.waitForFunction(()=>!document.querySelector('#annotation-view').hidden,{},{timeout:10000});await app.id('close-annotation').click();await page.waitForFunction(()=>document.querySelector('#annotation-view').hidden&&document.querySelector('#annotation-canvas').width===1&&!document.querySelector('#mark-playhead').disabled);
      assert.deepEqual(await page.evaluate(()=>{document.querySelector('#capture-markers').click();return ['mark-playhead','add-cover','apply-trim','apply-crop','export-video','play-pause','seek'].map(id=>document.getElementById(id).disabled);}),[true,true,true,true,true,false,false],'Markera and the edit controls are off while the image series runs; playback can still interrupt it');
      await page.waitForFunction(()=>document.querySelector('#image-count').textContent==='6 / 12',{},{timeout:15000}).catch(async()=>{throw Error(`Marks from review did not become images: ${await app.id('status').textContent()}`);});
      const images=()=>page.evaluate(()=>[...document.querySelectorAll('#image-list li')].map(li=>({label:`${li.querySelector('b').textContent} · ${li.querySelector('.bitext').textContent}`,src:li.querySelector('img').src,selected:li.querySelector('input').checked})));
      const removeImage=n=>app.id('image-list').getByRole('button',{name:`Ta bort bild ${n}`,exact:true}).click();
      const live=src=>page.evaluate(src=>__synthetic.urls.has(src),src);
      await app.id('image-list').locator('input').nth(1).uncheck();const before=await images();
      assert.deepEqual(await page.evaluate(()=>['recording-clock','timecode'].map(id=>document.getElementById(id).getAttribute('aria-live'))),['off','off'],'The clocks are not read out at every tick');
      assert.deepEqual(await app.id('image-list').locator('img').evaluateAll(nodes=>nodes.slice(0,2).map(node=>getComputedStyle(node.closest('.mini')).opacity)),['1','0.45'],'An image left out of the package is dimmed');
      await app.id('image-list').locator('.fler').first().click();assert.deepEqual(await page.evaluate(()=>{const row=document.querySelector('#image-list li.opp'),box=row.getBoundingClientRect();return [...row.querySelectorAll('.image-actions button')].map(node=>node.getBoundingClientRect()).filter(b=>!b.width||b.left<box.left||b.right>box.right||b.bottom>box.bottom).length;}),0,'Every image action fits inside its open row');
      assert.ok(before.every((image,i)=>new RegExp(`^Bild ${i+1} · \\d+,\\d\\d s$`).test(image.label)),`Image labels use a decimal comma: ${JSON.stringify(before.map(image=>image.label))}`);
      const alts=await app.id('image-list').locator('img').evaluateAll(nodes=>nodes.map(node=>node.alt));assert.ok(alts.every((alt,i)=>new RegExp(`^Bild ${i+1} vid \\d+,\\d\\d s$`).test(alt)),`Image alt texts use a decimal comma: ${JSON.stringify(alts)}`);
      await removeImage(2);assert.equal(await live(before[1].src),true,'The removed thumbnail stays alive while it can come back');assert.equal(await app.id('image-count').textContent(),'5 / 12');assert.equal(await app.id('status').textContent(),'Bild 2 togs bort. Tryck på Ångra eller Ctrl+Z om det var fel.');assert.equal(await focused(),'Ångra borttagning av bild 2');
      await app.id('image-list').locator('input').nth(0).uncheck();await app.id('image-list').locator('input').nth(0).check();assert.equal(await app.id('undo-remove').isHidden(),false,'A checkbox does not end the undo');
      await app.id('undo-remove').click();assert.equal(await live(before[1].src),true,'The restored thumbnail is still alive');assert.deepEqual(await images(),before,'The same image comes back in its place, still unchecked');assert.equal(await app.id('status').textContent(),'Bild 2 är tillbaka.');assert.equal(await focused(),'Dölj val för bild 2');
      await removeImage(2);await page.evaluate(()=>document.activeElement?.blur());await page.keyboard.press('Control+z');assert.deepEqual(await images(),before,'Ctrl+Z undoes an image removal');
      await removeImage(1);await app.id('image-list').getByRole('button',{name:'Flytta bild 1 nedåt',exact:true}).click();assert.equal(await app.id('undo-remove').isHidden(),true,'Moving an image ends the undo');
      const imageAction=name=>app.id('image-list').getByRole('button',{name,exact:true});
      assert.equal(await focused(),'Flytta bild 2 nedåt','Focus stays on the moved image');assert.equal(await app.id('status').textContent(),'Bild 1 flyttad till plats 2.');
      assert.equal(await imageAction('Flytta bild 1 uppåt').isDisabled(),true,'Upp is off on the first image');assert.equal(await imageAction('Flytta bild 5 nedåt').isDisabled(),true,'Ned is off on the last image');assert.equal(await imageAction('Flytta bild 2 uppåt').isDisabled(),false);
      await imageAction('Flytta bild 2 uppåt').click();assert.equal(await focused(),'Flytta bild 1 nedåt','At the first place focus moves to Ned');assert.equal(await app.id('status').textContent(),'Bild 2 flyttad till plats 1.');
      const order=await images();for(let n=0;n<4;n++)await page.keyboard.press('Enter');assert.equal(await focused(),'Flytta bild 5 uppåt','At the last place focus moves to Upp');assert.equal(await app.id('status').textContent(),'Bild 4 flyttad till plats 5.');
      await page.keyboard.press('Enter');assert.equal(await focused(),'Flytta bild 4 uppåt','Upp keeps focus in the middle of the list');assert.equal(await app.id('status').textContent(),'Bild 5 flyttad till plats 4.');
      for(let n=0;n<3;n++)await page.keyboard.press('Enter');assert.equal(await focused(),'Flytta bild 1 nedåt');assert.deepEqual(await images(),order,'Enter on the focused button moves the image back to where it was');
      assert.equal(await live(before[0].src),false,'The removed thumbnail is released when the undo ends');
      const second=(await images())[0].src;await removeImage(1);await app.number('trim-end',1);await app.id('apply-trim').click();assert.equal(await app.id('undo-remove').isHidden(),true,'A changed edit ends an image undo');assert.equal(await live(second),false);
      await removeImage(1);await app.export('undo-after-export.webm');
      assert.equal(await app.id('undo-remove').isDisabled(),false,'An export leaves the image list and the undo as they were');
      const markers=await app.id('marker-list').textContent();
      assert.deepEqual(await app.asked(false,()=>app.id('reset-work').click()),['Rensa allt arbete? Videon, bilderna, redigeringarna och texten försvinner.'],'Rensa arbete asks before it clears work');assert.match(await app.id('source-info').textContent(),/three-segments/,'No keeps the video');assert.equal(await app.id('marker-list').textContent(),markers,'No keeps the marked times');
      await app.reset();await assertResetReleased();assert.equal(await app.id('undo-remove').isHidden(),true);
      return {markers};
    });
    await check('K plays and pauses, comma and period step the review, but not while typing in a field',async()=>{
      await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));
      const time=()=>page.evaluate(()=>document.querySelector('#source-video').currentTime);
      const press=async key=>{await page.evaluate(()=>document.activeElement?.blur());await page.keyboard.press(key);};
      await page.evaluate(()=>{const s=document.querySelector('#seek');s.value='2';s.dispatchEvent(new Event('input'));});await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-2)<.05&&!document.querySelector('#source-video').seeking);
      await press('.');await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-2.1)<.02&&!document.querySelector('#source-video').seeking,{},{timeout:5000}).catch(async()=>{throw Error(`Period did not step forward: ${await time()}`);});
      await press(',');await press(',');await page.waitForFunction(()=>Math.abs(document.querySelector('#source-video').currentTime-1.9)<.02&&!document.querySelector('#source-video').seeking,{},{timeout:5000}).catch(async()=>{throw Error(`Comma did not step back: ${await time()}`);});
      await app.id('trim-start').focus();await page.keyboard.press('.');await page.waitForTimeout(200);assert.ok(Math.abs(await time()-1.9)<.02,'Period in a field is typing, not stepping');
      await press('k');await page.waitForFunction(()=>!document.querySelector('#source-video').paused&&document.querySelector('#play-label').textContent==='Pausa',{},{timeout:5000});
      await page.waitForFunction(()=>document.querySelector('#source-video').currentTime>2.2);await app.id('seek').focus();await page.keyboard.press('k');await page.waitForFunction(()=>document.querySelector('#source-video').paused,{},{timeout:1000}).catch(async()=>{throw Error(`K on the time slider did not pause: ${await time()}`);});
      const pausedAt=await time();await page.waitForTimeout(400);assert.ok(pausedAt<4&&Math.abs(await time()-pausedAt)<.02,`K paused at ${pausedAt}, before the end, and the time stands still`);assert.equal(await app.id('play-label').textContent(),'Spela','K pauses with focus on the time slider');
      await app.id('trim-start').focus();await page.keyboard.press('k');await page.waitForTimeout(300);assert.equal(await page.evaluate(()=>document.querySelector('#source-video').paused),true,'K in a field is typing, not playing');
      await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});const before=await time();await app.id('close-annotation').focus();await page.keyboard.press('k');await page.waitForTimeout(300);
      assert.deepEqual(await page.evaluate(()=>document.querySelector('#source-video').paused),true,'K in the image dialog does not play');assert.ok(Math.abs(await time()-before)<.02,'K in the image dialog does not move the time');await page.keyboard.press('.');await page.waitForTimeout(300);assert.ok(Math.abs(await time()-before)<.02,'Period in the image dialog does not step');
      await app.id('close-annotation').click();await page.waitForFunction(()=>document.querySelector('#annotation-canvas').width===1);
      const titles=await page.evaluate(()=>['play-pause','step-back','step-forward','mark-playhead'].map(id=>[document.getElementById(id).title,document.getElementById(id).getAttribute('aria-keyshortcuts')]));assert.deepEqual(titles,[['Spela eller pausa (K)','K'],['Bakåt 0,1 s (,)',','],['Framåt 0,1 s (.)','.'],['Markera tidpunkt vid spelhuvudet (M)','M']]);
      await app.reset();
      return {titles};
    });
    await check('Ändra loads a cut or a cover into the fields, and saving replaces it in place',async()=>{
      await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));
      const items=id=>app.id(id).locator('li > span').allTextContents(),button=(list,name)=>app.id(list).getByRole('button',{name,exact:true});
      await app.number('cut-start',1);await app.number('cut-end',2);await app.id('add-cut').click();await app.number('cut-start',3);await app.number('cut-end',4);await app.id('add-cut').click();
      await button('cut-list','Ändra klipp 1').click();
      assert.deepEqual([await app.id('cut-start').inputValue(),await app.id('cut-end').inputValue(),await app.id('add-cut-label').textContent()],['1','2','Spara klipp 1']);
      await app.number('cut-start',1.5);await app.number('cut-end',2.5);await app.id('add-cut').click();
      assert.deepEqual(await items('cut-list'),['Klipp 1: 1,50–2,50 s','Klipp 2: 3,00–4,00 s']);assert.equal(await app.id('add-cut-label').textContent(),'Ta bort mittavsnitt');
      await button('cut-list','Ändra klipp 2').click();await button('cut-list','Avbryt ändring av klipp 2').click();assert.equal(await app.id('add-cut-label').textContent(),'Ta bort mittavsnitt');
      await button('cut-list','Ändra klipp 2').click();await button('cut-list','Ta bort klipp 1').click();assert.equal(await app.id('add-cut-label').textContent(),'Ta bort mittavsnitt','Removing another item ends the edit, since the numbers shift');const cuts=()=>items('cut-list'),oneCut=await cuts();assert.equal(await app.id('status').textContent(),'Klipp 1 togs bort. Tryck på Ångra eller Ctrl+Z om det var fel.');await app.id('undo-remove').click();assert.equal((await cuts()).length,oneCut.length+1,'Ångra brings the clip back');assert.equal(await app.id('status').textContent(),'Klipp 1 är tillbaka.');await button('cut-list','Ta bort klipp 1').click();assert.deepEqual(await cuts(),oneCut);
      assert.deepEqual(await items('cut-list'),['Klipp 1: 3,00–4,00 s']);
      await app.tab('cover');await app.coverKind('frame');await app.id('cover-color').fill('#00ffff');
      for(const [id,value] of Object.entries({'cover-start':0,'cover-end':6,'cover-x':0.1,'cover-y':0.1,'cover-width':0.2,'cover-height':0.2}))await app.number(id,value);await app.id('add-cover').click();
      const coverFields=()=>page.evaluate(()=>[document.querySelector('input[name="cover-kind"]:checked').value,...['cover-color','cover-start','cover-end','cover-x','cover-y','cover-width','cover-height'].map(id=>document.getElementById(id).value)]);
      await app.id('cover-color').fill('#ff00ff');await app.coverKind('cover');for(const [id,value] of Object.entries({'cover-start':1,'cover-end':2,'cover-x':0.7,'cover-y':0.6,'cover-width':0.1,'cover-height':0.3}))await app.number(id,value);
      await button('cover-list','Ändra ram 1').click();
      assert.deepEqual(await coverFields(),['frame','#00ffff','0','6','0.1','0.1','0.2','0.2'],'Ändra brings back every value of the frame');
      assert.equal(await app.id('cover-color').isVisible(),true,'Loading a frame shows its colour');assert.equal(await app.id('add-cover-label').textContent(),'Spara ram 1');
      await app.number('cover-x',0.5);await app.number('cover-end',3);await app.id('add-cover').click();
      assert.deepEqual(await items('cover-list'),['Ram 1: 0,00–3,00 s']);assert.equal(await app.id('add-cover-label').textContent(),'Lägg till ram');
      await app.number('cover-x',0.9);await button('cover-list','Ändra ram 1').click();assert.equal(await app.id('cover-x').inputValue(),'0.5','The saved frame keeps its new x');
      await button('cover-list','Avbryt ändring av ram 1').click();assert.equal(await app.id('add-cover-label').textContent(),'Lägg till ram');
      assert.equal(await page.evaluate(()=>document.activeElement?.getAttribute('aria-label')),'Ändra ram 1','Avbryt leaves the focus on the same item');
      await app.coverKind('cover');for(const [id,value] of Object.entries({'cover-start':0,'cover-end':1,'cover-x':0.6009,'cover-y':0.6,'cover-width':0.2009,'cover-height':0.2}))await app.number(id,value);await app.id('add-cover').click();
      await app.coverKind('frame');await button('cover-list','Ändra svart ruta 2').click();
      assert.deepEqual([await app.coverKindValue(),await app.id('cover-color').isVisible(),await app.id('add-cover-label').textContent()],['cover',false,'Spara svart ruta 2'],'A black cover loads as a black cover');
      assert.deepEqual([await app.id('cover-x').inputValue(),await app.id('cover-width').inputValue()],['0.6009','0.2009'],'Ändra keeps the exact rectangle, so saving cannot shrink a redaction');
      await app.coverKind('frame');assert.equal(await app.id('add-cover-label').textContent(),'Spara ram 2');await app.id('add-cover').click();
      assert.deepEqual(await items('cover-list'),['Ram 1: 0,00–3,00 s','Ram 2: 0,00–1,00 s'],'Changing the kind while editing saves the new kind in place');
      await button('cover-list','Ta bort ram 2').click();const again=()=>app.id('import-video').setInputFiles(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));
      assert.match((await app.asked(false,again))[0]??'',/ Den senaste borttagningen går inte längre att ångra\.$/,'The import question names the undo a new video would end');assert.equal(await app.id('undo-remove').isHidden(),false,'No keeps the undo');await app.id('undo-remove').click();assert.deepEqual(await items('cover-list'),['Ram 1: 0,00–3,00 s','Ram 2: 0,00–1,00 s'],'The kept undo still restores the frame');
      assert.deepEqual(await app.asked(false,again),['Ersätta den öppna videon med filen? Redigeringarna, de markerade tidpunkterna och den exporterade videon försvinner. Bilderna och texten finns kvar.'],'An import asks before it replaces a video with edits');assert.equal(await app.id('status').textContent(),'Den öppna videon är kvar.');assert.match(await app.id('cut-list').textContent(),/Klipp 1/,'No keeps the cut');
      await button('cut-list','Ändra klipp 1').click();await app.pick(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));await page.waitForFunction(()=>!document.querySelector('#cut-list').children.length&&!document.querySelector('#export-video').disabled,{},{timeout:15000});
      assert.equal(await app.id('add-cut-label').textContent(),'Ta bort mittavsnitt','A new import ends the edit');
      await app.number('cut-start',1);await app.number('cut-end',2);await app.id('add-cut').click();await button('cut-list','Ändra klipp 1').click();await app.reset();
      await page.waitForFunction(()=>!document.querySelector('#cut-list').children.length,{},{timeout:10000});assert.equal(await app.id('add-cut-label').textContent(),'Ta bort mittavsnitt','Rensa ends the edit');
      await app.reset();
      return {};
    });
    await check('an edits file saves times and rectangles and reopens them on the same video only',async()=>{
      const fixture=join(ROOT,'artifacts/verification/phase4/three-segments.mp4');await app.import(fixture);
      await app.number('trim-start',0.5);await app.number('trim-end',5.5);await app.id('apply-trim').click();await app.number('cut-start',2);await app.number('cut-end',4);await app.id('add-cut').click();
      await app.tab('cover');await app.coverKind('frame');for(const [id,value] of Object.entries({'cover-start':0,'cover-end':6,'cover-x':0.1,'cover-y':0.1,'cover-width':0.2,'cover-height':0.2}))await app.number(id,value);await app.id('add-cover').click();await app.coverKind('cover');
      for(const [id,value] of Object.entries({'crop-x':0,'crop-y':0,'crop-width':0.5,'crop-height':0.5}))await app.number(id,value);await app.id('apply-crop').click();
      const saved=page.waitForEvent('download',{timeout:10000});await app.id('save-edits').click();const file=await saved;assert.equal(await file.failure(),null);assert.match(file.suggestedFilename(),/^three-segments-redigeringar-\d+\.json$/);const path=join(OUT,'edits.json');await file.saveAs(path);
      const doc=JSON.parse(await readFile(path,'utf8'));assert.equal(doc.format,'screenprompt-web-edits');assert.deepEqual(doc.edits.cuts,[{start:2,end:4}]);assert.equal(doc.edits.covers[0].kind,'frame');assert.deepEqual(doc.edits.crop,{x:0,y:0,width:.5,height:.5});
      const lists=async()=>({cuts:await app.id('cut-list').textContent(),covers:await app.id('cover-list').textContent(),keep:await app.id('keep-info').textContent(),crop:await app.id('crop-info').textContent()}),before=await lists();
      await app.reset();await app.import(fixture);assert.equal(await app.id('cut-list').textContent(),'');
      const other=join(OUT,'edits-other-video.json');await writeFile(other,JSON.stringify({...doc,video:{...doc.video,duration:9}}));await app.id('open-edits').setInputFiles(other);await page.waitForFunction(()=>/hör till en video på 9,00 s/.test(document.querySelector('#status').textContent));assert.equal(await app.id('cut-list').textContent(),'','A file for another video must change nothing');
      await app.id('open-edits').setInputFiles(path);await page.waitForFunction(()=>document.querySelector('#status').textContent==='Redigeringarna är öppnade: 1 mittklipp, 1 övertäckning och 0 tidpunkter.',{},{timeout:10000}).catch(async()=>{throw Error(`Opening the edits file failed: ${await app.id('status').textContent()}`);});
      assert.deepEqual(await lists(),before);assert.deepEqual([await app.id('trim-start').inputValue(),await app.id('trim-end').inputValue()],['0.5','5.5']);
      const many=join(OUT,'edits-thirteen-markers.json');await writeFile(many,JSON.stringify({...doc,edits:{...doc.edits,crop:{x:.3335,y:.25,width:.5,height:.5}},markers:Array.from({length:13},(_,i)=>Math.round((.3+i*.4)*100)/100)}));assert.deepEqual(await app.asked(false,async()=>{await app.id('open-edits').setInputFiles(many);await page.waitForFunction(()=>document.querySelector('#status').textContent==='Redigeringarna är oförändrade.',{},{timeout:10000});}),['Ersätt dina nuvarande redigeringar med filens? Trimning, klipp, övertäckningar, beskärning och tidpunkter byts ut.']);assert.deepEqual(await lists(),before);
      await app.asked(true,async()=>{await app.id('open-edits').setInputFiles(many);await page.waitForFunction(()=>/och 13 tidpunkter\.$/.test(document.querySelector('#status').textContent),{},{timeout:10000});}).catch(async()=>{throw Error(`Opening thirteen markers failed: ${await app.id('status').textContent()}`);});assert.equal(await app.id('marker-count').textContent(),'13 / 24');assert.deepEqual([await app.id('crop-x').inputValue(),await app.id('crop-width').inputValue()],['0.3335','0.5'],'An opened crop fills in its exact values');
      await app.id('capture-markers').click();await page.waitForFunction(()=>document.querySelector('#status').textContent==='12 av 13 tidpunkter blev bilder. Du kan behålla högst tolv bilder.',{},{timeout:30000}).catch(async()=>{throw Error(`Bulk capture over twelve: ${await app.id('status').textContent()}`);});assert.equal(await app.id('image-count').textContent(),'12 / 12');await app.id('capture-markers').click();await page.waitForFunction(()=>document.querySelector('#status').textContent==='Du har redan tolv bilder. Ta bort en bild först.',{},{timeout:5000});assert.equal(await app.id('image-count').textContent(),'12 / 12');
      await page.evaluate(()=>{const text=Blob.prototype.text;Blob.prototype.text=function(){Blob.prototype.text=text;return Promise.reject(new DOMException('A requested file or directory could not be found at the time an operation was processed.','NotFoundError'));};});await app.id('open-edits').setInputFiles(path);await page.waitForFunction(()=>document.querySelector('#status').textContent==='Filen kunde inte läsas. Välj den igen.',{},{timeout:10000}).catch(async()=>{throw Error(`Unreadable edits file: ${await app.id('status').textContent()}`);});
      await page.evaluate(()=>{const text=Blob.prototype.text;window.__releaseText=null;Blob.prototype.text=function(){return new Promise(resolve=>{window.__releaseText=()=>{Blob.prototype.text=text;resolve(text.call(this));};});};});await app.id('open-edits').setInputFiles(path);await page.waitForFunction(()=>typeof window.__releaseText==='function');
      await app.reset();await page.evaluate(()=>window.__releaseText());await page.waitForFunction(()=>document.querySelector('#status').textContent==='Videon byttes, ett jobb startade eller bilder togs medan filen lästes. Redigeringarna är oförändrade.',{},{timeout:10000}).catch(async()=>{throw Error(`Late edits file: ${await app.id('status').textContent()}`);});
      return {file:file.suggestedFilename(),before};
    });
    await check('timed colour frames are exported at the chosen place and listed by kind',async()=>{
      const fixture=join(ROOT,'artifacts/verification/phase4/three-segments.mp4');await app.import(fixture);
      await app.tab('cover');
      assert.equal(await app.id('cover-color').isHidden(),true,'Colour is only offered for frames');
      await app.coverKind('frame');assert.equal(await app.id('add-cover-label').textContent(),'Lägg till ram');await app.id('cover-color').fill('#00ffff');
      for(const [id,value] of Object.entries({'cover-start':0,'cover-end':6,'cover-x':0.5,'cover-y':0.5,'cover-width':0.3,'cover-height':0.3}))await app.number(id,value);await app.id('add-cover').click();
      assert.match(await app.id('cover-list').textContent(),/Ram 1: 0,00–\d+,\d\d s/);
      const file=await app.export('framed-video.webm'),bytes=frame(file,.5,'1280:720'),pixel=(x,y)=>{const offset=(y*1280+x)*3;return [...bytes.subarray(offset,offset+3)];};
      const edge=pixel(643,560),inside=pixel(760,560),outside=pixel(560,560);
      assert.ok(edge[1]>120&&edge[2]>120&&edge[0]<140,`Frame line must be cyan: ${edge}`);
      for(const value of [inside,outside])assert.ok(value[0]>150&&value[1]<90,`Outside the line the source stays red: ${value}`);
      await app.import(fixture);await app.coverKind('cover');assert.equal(await app.id('add-cover-label').textContent(),'Lägg till svart ruta');
      return {edge,inside,outside};
    });
    await check('delayed playback export preserves duration, masks and excludes middle segment',async()=>{
      await app.number('trim-start',0.5);await app.number('trim-end',5.5);await app.id('apply-trim').click();await app.number('cut-start',2);await app.number('cut-end',4);await app.id('add-cut').click();
      assert.match(await app.id('cut-list').textContent(),/^Klipp 1: 2,00–4,00 sÄndraTa bort$/);assert.match(await app.id('keep-info').textContent(),/^Exporten behåller 3,00 s av 6,0\d s, i 2 avsnitt\.$/);
      await app.tab('cover');
      for(const [id,value] of Object.entries({'cover-start':0,'cover-end':6,'cover-x':0.1,'cover-y':0.1,'cover-width':0.2,'cover-height':0.2}))await app.number(id,value);await app.id('add-cover').click();
      await page.evaluate(()=>{
        const play=HTMLMediaElement.prototype.play;window.__delayedExportStarts=0;
        HTMLMediaElement.prototype.play=async function(...args){
          if(!this.id&&this.src.startsWith('blob:')){__delayedExportStarts++;await new Promise(resolve=>setTimeout(resolve,450));}
          return play.apply(this,args);
        };
        window.__restoreExportPlay=()=>{HTMLMediaElement.prototype.play=play;delete window.__restoreExportPlay;};
      });
      try{
        const file=await app.export('edited-video.webm');
        const delayedStarts=await page.evaluate(()=>__delayedExportStarts);assert.equal(delayedStarts,2,'Both kept intervals must exercise delayed playback');
        return {...await verifyEditedFile(file),playbackStartDelayMs:450,delayedStarts};
      }finally{await page.evaluate(()=>__restoreExportPlay());}
    });
    await check('rejected and cancelled playback startup retain the completed export',async()=>{
      const previous=await readFile(join(OUT,'edited-video.webm'));
      for(const scenario of ['rejected','cancelled']){
        await page.evaluate(scenario=>{
          const play=HTMLMediaElement.prototype.play;window.__exportPlayPending=false;
          HTMLMediaElement.prototype.play=function(...args){
            if(!this.id&&this.src.startsWith('blob:')){
              __exportPlayPending=true;
              if(scenario==='rejected')return Promise.reject(new DOMException('Synthetic playback rejected','NotAllowedError'));
              return new Promise(resolve=>{window.__releaseExportPlay=resolve;}).then(()=>play.apply(this,args));
            }
            return play.apply(this,args);
          };
          window.__restoreExportPlay=()=>{HTMLMediaElement.prototype.play=play;delete window.__restoreExportPlay;};
        },scenario);
        try{
          await app.id('export-video').click();await page.waitForFunction(()=>__exportPlayPending);
          if(scenario==='cancelled')await app.id('cancel-job').click();
          await page.waitForFunction(()=>!document.querySelector('#export-video').disabled,{},{timeout:2000});
          assert.equal(await app.id('download-video').isDisabled(),false);await assertReleased();
          const pending=page.waitForEvent('download');await app.id('download-video').click();const file=await pending;
          const path=join(OUT,`preserved-after-${scenario}.webm`);await file.saveAs(path);assert.deepEqual(await readFile(path),previous);
        }finally{await page.evaluate(()=>{__restoreExportPlay();window.__releaseExportPlay?.();delete window.__releaseExportPlay;});}
      }
      return {scenarios:['rejected','cancelled'],deadlineMs:2000,previousExportBytes:previous.length};
    });
    await check('an export video the browser pauses mid-interval is restarted and the export completes',async()=>{
      // Chromium can pause the detached export video without any script call. Pause the second kept interval (from 4 s) natively once;
      // choose it by media time, since a restart after a spontaneous pause in the first interval is also a play() call.
      const previous=await readFile(join(OUT,'edited-video.webm'));
      await page.evaluate(()=>{
        const play=HTMLMediaElement.prototype.play,pause=HTMLMediaElement.prototype.pause,state=window.__exportPause={armed:false,paused:false,playsAfterPause:0};
        HTMLMediaElement.prototype.play=function(...args){
          const started=play.apply(this,args);
          if(this.isConnected||!this.src.startsWith('blob:'))return started;
          if(state.paused)state.playsAfterPause++;
          else if(!state.armed&&this.currentTime>=3.9){state.armed=true;started.then(()=>setTimeout(()=>{state.paused=true;pause.call(this);},300),()=>{});}
          return started;
        };
        window.__restoreExportPlay=()=>{HTMLMediaElement.prototype.play=play;delete window.__restoreExportPlay;};
      });
      try{
        const file=await app.export('browser-paused-video.webm'),pause=await page.evaluate(()=>__exportPause);
        assert.equal(pause.paused,true,'The second kept interval must be paused outside the export code');
        assert.ok(pause.playsAfterPause>=1,'The export must restart the paused video');
        assert.notDeepEqual(await readFile(file),previous,'The download must be a new export, not the retained one');
        return {...await verifyEditedFile(file),pauseAfterPlayingMs:300,playsAfterPause:pause.playsAfterPause};
      }finally{await page.evaluate(()=>__restoreExportPlay());}
    });
    await check('cancelled import and export waits preserve previous bytes and release late OPFS results',async()=>{
      const scenarios=[];
      for(const [kind,stage] of [['export','resume'],['export','sink'],['export','close'],['import','sink'],['import','append'],['import','close']]){
        const previousSource=await app.id('source-info').textContent(),previousExport=await app.id('export-info').textContent();
        const beforeDownload=page.waitForEvent('download');await app.id('download-video').click();const before=await beforeDownload,beforePath=join(OUT,`${kind}-${stage}-before.webm`);await before.saveAs(beforePath);const previousBytes=await readFile(beforePath);
        await page.evaluate(async({kind,stage})=>{
          const hold=window.__jobHold={kind,stage,ready:false,settled:false};
          const wait=value=>new Promise(resolve=>{hold.ready=true;hold.release=()=>{hold.settled=true;resolve(value);};});
          if(stage==='resume'){
            const own=Object.getOwnPropertyDescriptor(AudioContext.prototype,'resume'),resume=AudioContext.prototype.resume;
            AudioContext.prototype.resume=async function(...args){const value=await resume.apply(this,args);if(document.documentElement.dataset.job===kind&&!hold.used){hold.used=true;return wait(value);}return value;};
            hold.restore=()=>{if(own)Object.defineProperty(AudioContext.prototype,'resume',own);else delete AudioContext.prototype.resume;};
          }else{
            const {TemporaryStore}=await import('/lib/storage.mjs'),create=TemporaryStore.prototype.createSink;
            TemporaryStore.prototype.createSink=async function(...args){
              const sink=await create.apply(this,args);
              if(document.documentElement.dataset.job!==kind||hold.used)return sink;
              hold.used=true;hold.store=this;hold.sink=sink;
              if(stage==='sink')return wait(sink);
              const original=sink[stage].bind(sink);sink[stage]=async(...values)=>{
                const value=await original(...values);
                if(hold.ready)return value;
                if(stage==='close')hold.result=value;
                return wait(value);
              };
              return sink;
            };
            hold.restore=()=>{TemporaryStore.prototype.createSink=create;};
          }
        },{kind,stage});
        let abortMilliseconds,cache;
        try{
          if(kind==='import')await app.pick(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));else await app.id('export-video').click();
          await page.waitForFunction(()=>__jobHold.ready);
          const started=performance.now();await app.id('cancel-job').click();
          await page.waitForFunction(()=>document.documentElement.dataset.job==='idle'&&document.querySelector('#status').textContent.includes('Jobbet avbröts'),{},{timeout:1000});
          abortMilliseconds=performance.now()-started;
          assert.equal(await page.evaluate(()=>__jobHold.settled),false,'Job must return before the held operation settles');
          assert.equal(await app.id('source-info').textContent(),previousSource);assert.equal(await app.id('export-info').textContent(),previousExport);assert.equal(await app.id('download-video').isDisabled(),false);
          await assertReleased();
          const afterDownload=page.waitForEvent('download');await app.id('download-video').click();const after=await afterDownload,afterPath=join(OUT,`${kind}-${stage}-after.webm`);await after.saveAs(afterPath);assert.deepEqual(await readFile(afterPath),previousBytes);
          await page.evaluate(()=>__jobHold.release());
          if(stage!=='resume'){
            await page.waitForFunction(()=>__jobHold.settled&&!__jobHold.store.sinks.has(__jobHold.sink)&&(!__jobHold.result||!__jobHold.store.results.has(__jobHold.result)));
            cache=await page.evaluate(async()=>{
              const {store,sink}=__jobHold;
              // dispose/abort may still be completing disk deletion after removal from the ownership sets.
              if(__jobHold.result)await __jobHold.result.dispose();else await sink.abort();
              const available=await navigator.locks.request(`screenprompt-temporary-v1:${sink.name}`,{ifAvailable:true,mode:'exclusive'},lock=>Boolean(lock));
              let fileExists=false;try{await store.dir.getFileHandle(sink.name);fileExists=true;}catch(error){if(error.name!=='NotFoundError')throw error;}
              return {mode:store.mode,available,fileExists,ramBytes:store.ramBytes};
            });
            assert.deepEqual(cache,{mode:'OPFS',available:true,fileExists:false,ramBytes:0});
          }
        }finally{await page.evaluate(()=>{__jobHold.restore();__jobHold.release?.();});}
        // Prove a new import and edited export after each individual cancellation.
        await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));
        await app.number('trim-start',0.5);await app.number('trim-end',5.5);await app.id('apply-trim').click();await app.number('cut-start',2);await app.number('cut-end',4);await app.id('add-cut').click();
        for(const [id,value] of Object.entries({'cover-start':0,'cover-end':6,'cover-x':0.1,'cover-y':0.1,'cover-width':0.2,'cover-height':0.2}))await app.number(id,value);await app.id('add-cover').click();
        const next=await app.export(`next-after-${kind}-${stage}.webm`),edited=await verifyEditedFile(next);
        scenarios.push({kind,stage,abortMilliseconds,cache,previousBytes:previousBytes.length,nextEdited:edited});
      }
      return {deadlineMs:1000,scenarios};
    });
    await check('a marking being drawn leaves no trace and equals the finished one for every tool',async()=>{
      // Only edge smoothing may differ, in single pixels along a pen line. A trace of an older position is a whole stroke.
      const wrong=await page.evaluate(async()=>{
        const {AnnotationModel,PenTrail}=await import('/lib/annotations.mjs'),W=960,H=540,make=()=>Object.assign(document.createElement('canvas'),{width:W,height:H}),picture=make(),paint=picture.getContext('2d',{alpha:false});
        for(let i=0;i<200;i++){paint.fillStyle=`hsl(${i*37},60%,${30+i%50}%)`;paint.fillRect(i*53%W,i*91%H,90,60);}
        const base=await createImageBitmap(picture),result={};
        for(const tool of ['pen','arrow','rectangle','ellipse','cover','text']){
          const canvas=make(),model=new AnnotationModel(base,canvas),ctx=canvas.getContext('2d',{alpha:false}),pixels=()=>ctx.getImageData(0,0,W,H).data,first={x:.2,y:.5},trail=tool==='pen'?new PenTrail(first,{width:W,height:H},2.5):{points:[first],add(p){this.points[1]=p;}};
          model.add({tool:'pen',color:'#2050d0',size:9,points:[{x:.1,y:.5},{x:.5,y:.45},{x:.9,y:.5}]});
          const action=()=>({tool,color:'#d22020',size:7,text:'Åäö',points:trail.points});
          for(let i=1;i<200;i++){trail.add({x:.2+.6*i/200,y:.5+.3*Math.sin(i/14)+.03*Math.sin(i*2.1)});if(i%3)model.preview(action());}
          model.preview(action());const live=pixels();model.add(action());const done=pixels();result[tool]=live.reduce((n,value,i)=>n+(Math.abs(value-done[i])>60),0);
        }
        return result;
      });
      for(const [tool,count] of Object.entries(wrong))assert.ok(count<40,`${tool}: ${count} colour values differ`);return wrong;
    });
    await check('a second finger on the image neither draws nor leaves a trace',async()=>{
      await app.id('seek').fill('0.8');await app.id('seek').dispatchEvent('input');await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});await app.tool('pen');
      const seen=await page.evaluate(()=>{
        const canvas=document.querySelector('#annotation-canvas'),box=canvas.getBoundingClientRect(),ctx=canvas.getContext('2d'),pixels=()=>ctx.getImageData(0,0,canvas.width,canvas.height).data;
        // Made-up fingers have no pointer that the browser can capture.
        canvas.setPointerCapture=()=>{};
        const send=(type,id,x,y)=>canvas.dispatchEvent(new PointerEvent(type,{pointerId:id,pointerType:'touch',button:type==='pointermove'?-1:0,buttons:1,bubbles:true,clientX:box.x+box.width*x,clientY:box.y+box.height*y}));
        const count=()=>document.querySelector('#annotation-count').textContent,line=second=>{send('pointerdown',1,.3,.3);for(let i=1;i<20;i++){send('pointermove',1,.3+i*.01,.3);if(second&&i===8)send('pointerdown',2,.6,.7);if(second&&i>8)send('pointermove',2,.6+i*.005,.7);}const live=pixels();if(second)send('pointerup',2,.7,.7);const during=count();send('pointerup',1,.5,.3);return {live,during,after:count(),done:pixels()};};
        const two=line(true);document.querySelector('#annotation-undo').click();const one=line(false);delete canvas.setPointerCapture;
        const differ=(a,b)=>a.reduce((n,value,i)=>n+(Math.abs(value-b[i])>60),0);return {during:two.during,after:two.after,live:differ(two.live,one.live),done:differ(two.done,one.done)};
      });
      assert.deepEqual(seen,{during:'0 / 64',after:'1 / 64',live:0,done:0});
      await app.asked(true,()=>app.id('close-annotation').click());await app.id('annotation-view').waitFor({state:'hidden'});return seen;
    });
    await check('annotation tools, flattened PNG, selected-image ZIP and independent draft',async()=>{
      await app.id('seek').fill('0.8');await app.id('seek').dispatchEvent('input');await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});
      await app.id('annotation-color').fill('#ffffff');await app.number('annotation-size',8);
      for(const [tool,x,y,endX,endY] of [['pen',.1,.5,.3,.6],['ellipse',.35,.1,.65,.35],['rectangle',.4,.4,.6,.5],['arrow',.1,.8,.4,.85],['text',.05,.05,.1,.1],['cover',.55,.55,.8,.8]]){
        await app.tool(tool);await app.id('annotation-text').fill('KLART');
        for(const [id,value] of Object.entries({'annotation-x':x,'annotation-y':y,'annotation-end-x':endX,'annotation-end-y':endY}))await app.number(id,value);
        await app.id('annotation-add').click();
      }
      assert.match(await app.id('annotation-count').textContent(),/6/);await app.id('annotation-undo').click();assert.match(await app.id('annotation-count').textContent(),/5/);await app.id('annotation-redo').click();
      await app.id('annotation-x').focus();
      for(const id of ['annotation-x','annotation-y','annotation-end-x','annotation-end-y','annotation-add']){
        assert.equal(await page.evaluate(()=>document.activeElement.id),id);
        assert.equal(await page.evaluate(()=>{const active=document.activeElement.getBoundingClientRect(),foot=document.querySelector('.fot').getBoundingClientRect();return active.top>=0&&active.bottom<=foot.top;}),true,`${id} keyboard focus must be visible above the foot`);
        if(id!=='annotation-add')await page.keyboard.press('Tab');
      }
      const wording='Stänga utan att behålla markeringarna? 6 markeringar försvinner.',asking=()=>page.evaluate(()=>{const box=document.querySelector('#question');return box.open?`${document.querySelector('#question-title').textContent} ${document.querySelector('#question-text').textContent}`:null;});
      for(let n=0;n<3;n++){
        await page.keyboard.press('Escape');assert.equal(await asking(),wording,`Escape ${n+1} with marks asks before closing`);
        for(let tab=0;tab<4;tab++){await page.keyboard.press('Tab');assert.equal(await page.evaluate(()=>{const active=document.activeElement;return active===document.body||document.querySelector('#question').contains(active);}),true,'The focus stays in the question');}
        await page.keyboard.press('Escape');assert.equal(await asking(),null,'Escape in the question keeps the image');assert.equal(await app.id('annotation-view').isVisible(),true);
      }
      assert.deepEqual(await app.asked(false,()=>app.id('close-annotation').click()),[wording],'Stäng with marks asks before closing');assert.equal(await app.id('annotation-view').isVisible(),true);
      assert.equal(await app.id('status').textContent(),'Bilden är kvar. Välj Behåll bilden för att lägga den i ditt bildurval.');assert.match(await app.id('annotation-count').textContent(),/^6 /);
      await app.id('annotation-view').screenshot({path:join(OUT,'annotation-light.png')});await app.id('save-annotation').click();await app.id('annotation-view').waitFor({state:'hidden'});
      await app.id('theme').selectOption('dark');await page.screenshot({path:join(OUT,'review-dark.png'),fullPage:true});await app.id('capture-frame').click();await app.id('annotation-view').screenshot({path:join(OUT,'annotation-dark.png')});await app.id('save-annotation').click();await app.id('annotation-view').waitFor({state:'hidden'});await app.id('theme').selectOption('light');
      const kept=await app.id('image-count').textContent();await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});await app.id('annotation-add').click();
      const discard=await app.asked(true,()=>page.keyboard.press('Escape'));await page.waitForFunction(()=>document.querySelector('#annotation-view').hidden&&document.querySelector('#annotation-canvas').width===1);
      assert.deepEqual(discard,['Stänga utan att behålla markeringarna? 1 markering försvinner.']);assert.equal(await app.id('image-count').textContent(),kept,'A discarded image is not added');assert.equal(await app.id('status').textContent(),'Bilden stängdes utan att behållas. Ditt bildurval är oförändrat.');
      await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});await page.keyboard.press('Escape');await app.id('annotation-view').waitFor({state:'hidden',timeout:3000});
      await app.id('image-list').getByRole('checkbox').nth(1).uncheck();
      await app.id('original-input').fill('ORIGINAL_PRIVATE_UNSELECTED');await app.id('commit-original').click();await app.id('generate-draft').click();
      assert.equal(await app.id('original-text').inputValue(),'ORIGINAL_PRIVATE_UNSELECTED');assert.equal(await app.id('original-text').getAttribute('readonly'),'');
      await app.id('prompt-draft').fill('Min ändrade prompt, med åäö.');await app.id('copy-prompt').click();assert.equal(await page.evaluate(()=>window.__synthetic.clipboard.text),'Min ändrade prompt, med åäö.');
      const download=page.waitForEvent('download');await app.id('download-package').click();const file=await download;const zipPath=join(OUT,'prompt-package.zip');await file.saveAs(zipPath);const entries=zipEntries(await readFile(zipPath));
      assert.deepEqual([...entries.keys()],['prompt.txt','bild-01.png']);assert.equal(entries.get('prompt.txt').toString('utf8'),'Min ändrade prompt, med åäö.');const pngPath=join(OUT,'annotated.png');await writeFile(pngPath,entries.get('bild-01.png'));
      const png=frame(pngPath,0),center=(Math.floor(.67*180)*320+Math.floor(.67*320))*3;assert.ok([...png.subarray(center,center+3)].every(v=>v<12),'PNG cover leaked source pixels');
      const inkRegions={pen:[.09,.48,.31,.62],ellipse:[.34,.09,.66,.36],rectangle:[.39,.39,.61,.51],arrow:[.09,.78,.42,.88],text:[.04,.04,.35,.13]};const ink={};
      for(const [tool,[x1,y1,x2,y2]] of Object.entries(inkRegions)){let count=0;for(let y=Math.floor(y1*180);y<y2*180;y++)for(let x=Math.floor(x1*320);x<x2*320;x++){const offset=(y*320+x)*3;if(png[offset]>200&&png[offset+1]>200&&png[offset+2]>200)count++;}assert.ok(count>5,`${tool} absent from exported PNG`);ink[tool]=count;}
      return {entries:[...entries.keys()],bytes:(await readFile(zipPath)).length,inkPixels:ink};
    });
    await check('edited draft survives cancelled regeneration and clipboard denial has fallback',async()=>{
      const draft=await app.id('prompt-draft').inputValue();assert.equal((await app.asked(false,()=>app.id('generate-draft').click())).length,1);assert.equal(await app.id('prompt-draft').inputValue(),draft);
      await page.evaluate(()=>navigator.clipboard.writeText=async()=>{throw new DOMException('Synthetic denial','NotAllowedError');});await app.id('copy-prompt').click();assert.match(await app.id('status').textContent(),/Ctrl\+C/);assert.equal(await page.evaluate(()=>getSelection().toString()||document.querySelector('#prompt-draft').value.slice(document.querySelector('#prompt-draft').selectionStart,document.querySelector('#prompt-draft').selectionEnd)),draft);
      const imageAction=name=>app.id('image-list').getByRole('button',{name,exact:true}),pngName=/^ScreenPrompt-bild-01-0,\d\ds\.png$/;
      let pngDownload=page.waitForEvent('download');await imageAction('PNG: ladda ned bild 1').click();const pngFirst=await pngDownload;assert.match(pngFirst.suggestedFilename(),pngName,'The PNG name carries the place and time of the image');assert.equal(await app.id('status').textContent(),`Bild 1 laddas ned som ${pngFirst.suggestedFilename()}.`);await pngFirst.saveAs(join(OUT,'png-first.png'));
      await imageAction('Flytta bild 1 nedåt').click();pngDownload=page.waitForEvent('download',{timeout:5000}).catch(async()=>{throw new Error(`A second image with the same name must download: ${await app.id('status').textContent()}`);});await imageAction('PNG: ladda ned bild 1').click();const pngSecond=await pngDownload;assert.equal(pngSecond.suggestedFilename(),pngFirst.suggestedFilename());await pngSecond.saveAs(join(OUT,'png-second.png'));assert.equal((await readFile(join(OUT,'png-first.png'))).equals(await readFile(join(OUT,'png-second.png'))),false,'The second PNG is the other image');
      await imageAction('Flytta bild 2 uppåt').click();
      await imageAction('Kopiera bild 1 som PNG').click();assert.equal(await page.evaluate(()=>__synthetic.clipboard.items[0].types[0]),'image/png');assert.equal(await app.id('status').textContent(),'Bild 1 är kopierad som PNG. Kontrollera inklistringen i mottagarappen.');
      await page.evaluate(()=>navigator.clipboard.write=async()=>{throw Error('Synthetic PNG denial');});const pending=page.waitForEvent('download');await app.id('image-list').getByRole('button',{name:'Kopiera bild 1 som PNG',exact:true}).click();const file=await pending;await file.saveAs(join(OUT,'clipboard-fallback.png'));assert.ok((await readFile(join(OUT,'clipboard-fallback.png'))).equals(await readFile(join(OUT,'annotated.png'))),'PNG clipboard fallback changed flattened bytes');assert.match(file.suggestedFilename(),pngName);assert.equal(await app.id('status').textContent(),'PNG-urklipp kunde inte användas. Bild 1 laddas ned i stället.');
    });
    await check('invalid media and unsupported export keep prior source and completed output',async()=>{
      const previous=await app.id('source-info').textContent();await app.pick({name:'broken.webm',mimeType:'video/webm',buffer:Buffer.from('not a video')});await page.waitForFunction(()=>document.querySelector('#status-row').classList.contains('f')&&!document.querySelector('#start-recording').disabled);assert.equal(await app.id('source-info').textContent(),previous);
      await page.evaluate(()=>{window.__oldSupported=MediaRecorder.isTypeSupported;MediaRecorder.isTypeSupported=()=>false;});await app.id('export-video').click();await page.waitForFunction(()=>document.querySelector('#status-row').classList.contains('f')&&!document.querySelector('#start-recording').disabled);assert.match(await app.id('status').textContent(),/format/);assert.equal(await app.id('download-video').isEnabled(),true);await page.evaluate(()=>MediaRecorder.isTypeSupported=window.__oldSupported);await app.id('theme').selectOption('dark');await page.screenshot({path:join(OUT,'error-dark.png'),fullPage:true});await app.id('theme').selectOption('light');
    });
    await check('three reset and reimport cycles restore visible frames and release resources in both themes',async()=>{
      await app.reset();await assertResetReleased();const cycles=[];
      for(let cycle=1;cycle<=3;cycle++){
        const theme=cycle===2?'dark':'light';await app.id('theme').selectOption(theme);await assertEmptyBuffers();
        await app.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));assert.deepEqual((await buffers())['review-canvas'],[1280,720]);
        assert.equal(await app.id('empty-stage').isHidden(),true);
        assert.equal(await app.id('review-canvas').evaluate(canvas=>canvas.getContext('2d').getImageData(10,10,1,1).data[0]>100),true,'Reimported review must contain the red fixture frame');
        await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});assert.deepEqual((await buffers())['annotation-canvas'],[1280,720]);
        assert.equal(await app.id('annotation-canvas').evaluate(canvas=>canvas.getContext('2d').getImageData(10,10,1,1).data[0]>100),true,'New frame must restore annotation pixels');
        await app.id('close-annotation').click();await page.waitForFunction(()=>document.querySelector('#annotation-canvas').width===1);assert.deepEqual((await buffers())['annotation-canvas'],[1,1]);
        await app.id('capture-frame').click();await app.tool('rectangle');
        await app.id('annotation-add').click();assert.match(await app.id('annotation-count').textContent(),/^1 /);await app.id('save-annotation').click();await page.waitForFunction(()=>document.querySelector('#annotation-canvas').width===1);
        await app.number('trim-end',1);await app.id('apply-trim').click();const file=await app.export(`reuse-${cycle}-${theme}.webm`);assert.ok(Number(probe(file).format.duration)>.5);assert.ok(frame(file,.25).some(value=>value>40));
        await app.reset();cycles.push({cycle,theme,resources:await assertResetReleased(),buffers:await buffers()});
      }
      return cycles;
    });
    // `main` leaves out the checks that `review` runs, so the two can run beside each other.
    if(suite!=='main'){await wayChecks({check,context,Workspace,ROOT,OUT,baseURL,errors:report.errors});
    await reviewChecks({check,context,Workspace,ROOT,OUT,baseURL,errors:report.errors});}
    await check('real OPFS and Web Locks protect another tabs active file',async()=>{
      const name=await page.evaluate(async()=>{const {TemporaryStore}=await import('/lib/storage.mjs');const store=window.__cacheTest=await new TemporaryStore().init();if(store.mode!=='OPFS')throw Error('Actual OPFS unavailable in test browser');const sink=await store.createSink();await sink.append(new Blob(['active-owned-by-first-tab']));window.__cacheResult=await sink.close();const stale=await store.dir.getFileHandle('sp-v1-test-stale.media',{create:true});const writer=await stale.createWritable();await writer.write('stale');await writer.close();const foreign=await store.dir.getFileHandle('foreign-test.keep',{create:true});const other=await foreign.createWritable();await other.write('foreign');await other.close();return __cacheResult.name;});
      const second=await context.newPage();await second.goto(baseURL);await second.locator('#start-recording').waitFor();const result=await second.evaluate(async name=>{const {TemporaryStore}=await import('/lib/storage.mjs');const store=await new TemporaryStore().init();await store.cleanup({maxAge:-1,softBytes:0});const active=await(await store.dir.getFileHandle(name)).getFile();const foreign=await(await store.dir.getFileHandle('foreign-test.keep')).getFile();const activeText=await active.text(),foreignText=await foreign.text();let stale=false;try{await store.dir.getFileHandle('sp-v1-test-stale.media');stale=true;}catch{}await store.dir.removeEntry('foreign-test.keep');await store.dispose();return {active:activeText,foreign:foreignText,stale};},name);assert.deepEqual(result,{active:'active-owned-by-first-tab',foreign:'foreign',stale:false});await page.evaluate(async()=>{await __cacheResult.dispose();await __cacheTest.dispose();});await second.close();return result;
    });
    await check('RAM fallback and unavailable capture stay usable for import and export',async()=>{
      const fallbackContext=await browser.newContext({baseURL,acceptDownloads:true});await fallbackContext.addInitScript(installSyntheticMedia);await fallbackContext.addInitScript(()=>{Object.defineProperty(navigator.storage,'getDirectory',{configurable:true,value:undefined});Object.defineProperty(navigator.mediaDevices,'getDisplayMedia',{configurable:true,value:undefined});Object.defineProperty(window,'localStorage',{configurable:true,get(){throw new DOMException('Synthetic storage denial','SecurityError');}});});
      const fallbackPage=await fallbackContext.newPage();const fallback=new Workspace(fallbackPage,OUT);await fallbackPage.goto(baseURL);await fallback.ready();assert.equal(await fallback.id('start-recording').isDisabled(),true);assert.match(await fallback.id('storage-info').textContent(),/RAM/);await fallback.id('theme').selectOption('dark');await fallback.import(join(ROOT,'artifacts/verification/phase4/three-segments.mp4'));await fallback.number('trim-end',1);await fallback.id('apply-trim').click();const file=await fallback.export('ram-fallback.webm');assert.ok(Number(probe(file).format.duration)>.5);await fallback.reset();await fallbackContext.close();
    });
  }
  assert.deepEqual(report.errors,[],'Uncaught application errors');assert.ok(report.requests.every(url=>url.startsWith(baseURL)||url.startsWith('blob:')||url.startsWith('data:')),'External app request');
  assert.equal(failures,0,`${failures} checks failed`);report.passed=true;
  }
}catch(error){report.passed=false;report.failure=error.stack;console.error(error);if(page){report.failureState=await page.evaluate(()=>({status:document.querySelector('#status')?.textContent,source:document.querySelector('#source-info')?.textContent,export:document.querySelector('#export-info')?.textContent,quality:document.querySelector('#source-video')?.getVideoPlaybackQuality?.(),recorderEvents:window.__synthetic?.recorderEvents})).catch(()=>null);console.error(JSON.stringify(report.failureState));await page.screenshot({path:join(OUT,'failure.png'),fullPage:true}).catch(()=>{});}process.exitCode=1;}
finally {await context?.close().catch(()=>{});await browser?.close().catch(()=>{});await browserServer?.close().catch(()=>{});server?.kill();report.finishedUtc=new Date().toISOString();await writeFile(join(OUT,'browser-proof.json'),JSON.stringify(report,null,2));console.log(JSON.stringify({passed:report.passed,checks:report.checks.length,report:join(OUT,'browser-proof.json')}));}
