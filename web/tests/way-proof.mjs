import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readFile } from 'node:fs/promises';
import { join } from 'node:path';

// The way itself: three stops, one question box, the tabs and the handles that can be dragged.
export async function wayChecks({check,context,Workspace,ROOT,OUT,baseURL,errors}){
  const page=await context.newPage();page.on('pageerror',error=>errors.push(error.message));const app=new Workspace(page,OUT);await page.goto(baseURL);await app.ready();
  const three=join(ROOT,'artifacts/verification/phase4/three-segments.mp4');
  const band=()=>page.evaluate(()=>[...document.querySelectorAll('[data-stop]')].map(stop=>[stop.dataset.stop,stop.getAttribute('aria-current'),stop.querySelector('.sl').textContent]));
  const focused=()=>page.evaluate(()=>document.activeElement.id||document.activeElement.closest('[data-stop]')?.dataset.stop||document.activeElement.tagName),near=(value,wanted,within,what)=>assert.ok(Math.abs(value-wanted)<=within,`${what}: ${value}, wanted ${wanted}`);
  const drag=async(from,to)=>{await page.mouse.move(from.x,from.y);await page.mouse.down();await page.mouse.move((from.x+to.x)/2,(from.y+to.y)/2);await page.mouse.move(to.x,to.y);await page.mouse.up();};
  const middle=async selector=>{const box=await page.locator(selector).boundingBox();assert.ok(box,`${selector} is drawn`);return {x:box.x+box.width/2,y:box.y+box.height/2};};
  await check('the way shows one step at a time and says how far each one has come',async()=>{
    assert.deepEqual(await band(),[['record','step','Ingen video än'],['review',null,'Inga bilder'],['handoff',null,'Ingen text']]);
    for(const stop of ['review','handoff','record']){
      await page.locator(`[data-stop="${stop}"] button`).focus();await page.keyboard.press('Enter');
      assert.deepEqual(await page.evaluate(()=>[...document.querySelectorAll('[data-step]:not([hidden])')].map(node=>node.dataset.step)),[stop]);
      assert.deepEqual((await band()).filter(([,current])=>current).map(([name])=>name),[stop]);
      assert.deepEqual(await page.evaluate(()=>[...document.querySelectorAll('[data-foot]')].filter(node=>node.checkVisibility()).map(node=>node.dataset.foot).filter((value,i,all)=>all.indexOf(value)===i)),[stop],'The foot belongs to the step');
      assert.equal(await page.evaluate(()=>document.activeElement.checkVisibility()),true,'The focus is never left on something hidden');
    }
    await app.import(three);assert.equal(await app.step(),'review');assert.notEqual((await band())[0][2],'Ingen video än');
    await app.id('to-handoff').click();assert.equal(await app.step(),'handoff');await app.id('prompt-draft').fill('Beskriv felet.');assert.notEqual((await band())[2][2],'Ingen text');
    return {band:await band()};
  });
  await check('the question box keeps the work on Escape and gives the focus back',async()=>{
    await app.go('review');const source=await app.id('source-info').textContent();
    await app.id('reset-work').focus();await page.keyboard.press('Enter');await page.waitForFunction(()=>document.querySelector('#question').open);
    assert.equal(await focused(),'question-stay','The safe answer has the focus');
    assert.equal(await page.evaluate(()=>document.querySelector('#question').matches(':modal')),true,'The page behind cannot be used');
    await page.keyboard.press('Escape');await page.waitForFunction(()=>!document.querySelector('#question').open);
    assert.equal(await app.id('source-info').textContent(),source);assert.equal(await focused(),'reset-work');
    await page.keyboard.press('Enter');await page.waitForFunction(()=>document.querySelector('#question').open);await page.keyboard.press('Enter');await page.waitForFunction(()=>!document.querySelector('#question').open);
    assert.equal(await app.id('source-info').textContent(),source,'Enter on the safe answer keeps the work');
  });
  await check('the tabs work with the arrow keys and show one panel',async()=>{
    await app.tab('image');await page.locator('#tab-image').focus();const seen=[];
    for(const key of ['ArrowRight','ArrowRight','ArrowRight','ArrowRight','ArrowRight','ArrowLeft','Home','End']){
      await page.keyboard.press(key);const now=await page.evaluate(()=>({focus:document.activeElement.dataset.tab,selected:[...document.querySelectorAll('[data-tab][aria-selected="true"]')].map(node=>node.dataset.tab),panels:[...document.querySelectorAll('[data-panel]')].filter(node=>node.checkVisibility()).map(node=>node.dataset.panel)}));
      assert.deepEqual(now.selected,[now.focus]);assert.deepEqual(now.panels,[now.focus]);seen.push(now.focus);
    }
    assert.deepEqual(seen,['cut','cover','crop','export','image','export','image','export']);
  });
  await check('dragging the ends on the timeline changes the cut that is being edited',async()=>{
    await app.number('cut-start',1);await app.number('cut-end',2);await app.id('add-cut').click();await app.button('Ändra klipp 1').click();
    await page.locator('#timeline').scrollIntoViewIfNeeded();const track=await page.locator('#timeline-handles').boundingBox(),duration=await page.evaluate(()=>document.querySelector('#source-video').duration),at=time=>track.x+time/duration*track.width;
    for(const [side,to,id] of [[1,3,'cut-end'],[0,.5,'cut-start']]){const from=await middle(`#timeline-handles [data-side="${side}"]`);await drag(from,{x:at(to),y:from.y});near(Number(await app.id(id).inputValue()),to,.08,id);}
    const from=await middle('#timeline-handles [data-side="0"]');await drag(from,{x:at(5),y:from.y});
    const [start,end]=await page.evaluate(()=>['cut-start','cut-end'].map(id=>Number(document.getElementById(id).value)));assert.ok(start<end,`The ends never cross: ${start}–${end}`);
    await app.button('Avbryt ändring av klipp 1').click();assert.match(await app.id('cut-list').textContent(),/Klipp 1: 1,00–2,00 s/,'An abandoned drag changes nothing');assert.equal(await page.locator('#timeline-handles [data-side]').count(),0);
    await app.button('Ta bort klipp 1').click();return {start,end};
  });
  await check('the box on the picture follows the fields and its corners can be dragged',async()=>{
    await app.tab('crop');for(const [id,value] of Object.entries({'crop-x':.2,'crop-y':.2,'crop-width':.4,'crop-height':.4}))await app.number(id,value);
    await page.locator('#review-canvas').scrollIntoViewIfNeeded();const picture=await page.locator('#review-canvas').boundingBox(),box=await page.locator('#frame-box').boundingBox();
    near((box.x-picture.x)/picture.width,.2,.01,'left');near(box.width/picture.width,.4,.01,'width');
    await drag(await middle('#frame-box [data-corner="se"]'),{x:picture.x+picture.width*.8,y:picture.y+picture.height*.7});
    const values=await page.evaluate(()=>['x','y','width','height'].map(name=>Number(document.getElementById(`crop-${name}`).value)));
    [.2,.2,.6,.5].forEach((wanted,i)=>near(values[i],wanted,.03,['x','y','width','height'][i]));
    await app.tab('image');assert.equal(await page.locator('#frame-box').isVisible(),false,'The box belongs to its tab');return {values};
  });
  await check('a dragged change that is not saved stops the picture and the export until it is saved or dropped',async()=>{
    const refused=async(id,pattern)=>{await app.id(id).click();await page.waitForFunction(()=>document.querySelector('#status-row').classList.contains('f'));assert.match(await app.id('status').textContent(),pattern);assert.equal(await page.evaluate(()=>document.documentElement.dataset.job),'idle');assert.equal(await app.id('annotation-view').isVisible(),false);};
    await app.id('clear-crop').click();
    for(const [id,value] of Object.entries({'cover-start':0,'cover-end':2,'cover-x':.1,'cover-y':.1,'cover-width':.2,'cover-height':.2}))await app.number(id,value);await app.id('add-cover').click();
    await app.button('Ändra svart ruta 1').click();await page.locator('#review-canvas').scrollIntoViewIfNeeded();const picture=await page.locator('#review-canvas').boundingBox();
    await drag(await middle('#frame-box [data-corner="se"]'),{x:picture.x+picture.width*.7,y:picture.y+picture.height*.7});
    await refused('capture-frame',/^Ändringen av svart ruta 1 är inte sparad\. Välj Spara svart ruta 1/);await refused('export-video',/^Ändringen av svart ruta 1 är inte sparad/);
    await app.id('add-cover').click();await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});
    const inside=await page.evaluate(()=>{const c=document.querySelector('#annotation-canvas');return [...c.getContext('2d').getImageData(Math.floor(c.width*.6),Math.floor(c.height*.6),1,1).data].slice(0,3);});assert.deepEqual(inside,[0,0,0],'The saved box covers the picture out to the dragged corner');
    await page.keyboard.press('Escape');await app.id('annotation-view').waitFor({state:'hidden'});
    await app.tab('crop');await app.number('crop-width',.5);await refused('export-video',/^Beskärningen är inte använd/);await app.id('apply-crop').click();
    await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});await page.keyboard.press('Escape');await app.id('annotation-view').waitFor({state:'hidden'});return {inside};
  });
  await check('a chosen image that lacks a later black cover says so in the list, at the handoff and in the package status',async()=>{
    const box=async(from,to,kind='cover')=>{await app.coverKind(kind);for(const [id,value] of Object.entries({'cover-start':from,'cover-end':to,'cover-x':.1,'cover-y':.1,'cover-width':.2,'cover-height':.2}))await app.number(id,value);await app.id('add-cover').click();};
    const goTo=async time=>{await page.evaluate(value=>{const seek=document.querySelector('#seek');seek.value=String(value);seek.dispatchEvent(new Event('input'));},time);await page.waitForFunction(value=>{const video=document.querySelector('#source-video');return !video.seeking&&Math.abs(video.currentTime-value)<.05;},time);};
    const take=async()=>{const before=await page.locator('#image-list li').count();await app.id('capture-frame').click();await app.id('annotation-view').waitFor({state:'visible'});await app.id('save-annotation').click();await page.waitForFunction(count=>document.querySelectorAll('#image-list li').length===count+1,before);};
    const warned=()=>page.evaluate(()=>['#image-list li','#handoff-rows tr'].map(rows=>[...document.querySelectorAll(rows)].map((row,i)=>row.querySelector('.saknar:not([hidden])')?i:null).filter(i=>i!==null)));
    const status=()=>app.id('status').textContent();
    await app.reset();await app.import(three);await goTo(1);await take();await goTo(5);await take();assert.deepEqual(await warned(),[[],[]]);
    await box(0,2,'frame');assert.deepEqual(await warned(),[[],[]],'A frame hides nothing');
    await box(0,2);assert.deepEqual(await warned(),[[0],[1]],'Only the image inside the time of the cover');assert.match(await status(),/Bild 1 saknar en svart ruta\. Ta om bilden\.$/);
    const described=await page.evaluate(()=>{const box=document.querySelector('#image-list li input'),note=document.getElementById(box.getAttribute('aria-describedby'));return note?.textContent;});assert.match(described,/^En svart ruta saknas i bilden/);
    for(const theme of ['light','dark']){await page.locator('#theme').selectOption(theme);await app.go('review');await page.locator('#image-list').scrollIntoViewIfNeeded();await page.evaluate(()=>scrollTo(0,0));await page.screenshot({path:join(OUT,`bildvarning-granska-${theme}.png`)});await app.go('handoff');await page.screenshot({path:join(OUT,`bildvarning-lamna-${theme}.png`)});}
    await page.locator('#theme').selectOption('system');
    const size=page.viewportSize();await page.setViewportSize({width:390,height:844});assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),'The warning fits a phone');await page.locator('#handoff-rows .saknar:not([hidden])').evaluate(node=>node.scrollIntoView({block:'center'}));await page.screenshot({path:join(OUT,'bildvarning-mobil.png')});await page.setViewportSize(size);
    const download=page.waitForEvent('download');await app.id('download-package').click();await download;assert.match(await status(),/2 valda PNG-bilder\. Bild 1 saknar en svart ruta\. Ta om bilden\.$/);
    await app.go('review');const first=page.locator('#image-list li input').first();await first.uncheck();assert.deepEqual(await warned(),[[],[]],'An image that stays behind needs no warning');await first.check();assert.deepEqual(await warned(),[[0],[1]]);
    await app.button('Ta bort svart ruta 2').click();assert.deepEqual(await warned(),[[],[]]);await app.id('undo-remove').click();assert.deepEqual(await warned(),[[0],[1]],'Undo brings the cover and the warning back');
    await goTo(1);await take();assert.deepEqual(await warned(),[[0],[1]],'The new image has the cover');
    await app.button('Ta bort bild 1').click();assert.deepEqual(await warned(),[[],[]]);await app.id('undo-remove').click();assert.match(await status(),/^Bild 1 är tillbaka\. Bild 1 saknar en svart ruta/);
    const other=join(OUT,'another-video.mp4'),made=spawnSync('ffmpeg',['-v','error','-y','-f','lavfi','-i','color=c=lime:s=320x240:r=30:d=6','-c:v','libx264','-pix_fmt','yuv420p',other],{windowsHide:true});assert.equal(made.status,0);
    await app.import(other);assert.deepEqual(await warned(),[[0],[1]],'A new video does not repair the old image');
    await box(0,6);assert.deepEqual(await warned(),[[0],[1]],'Covers in another video say nothing about these images');
    await app.import(three);assert.deepEqual(await warned(),[[0],[1]]);
    await box(0,6);assert.deepEqual(await warned(),[[0,1],[1,2]],'The same video opened again is still the video of the images');
    await app.button('Ta bort svart ruta 1').click();assert.deepEqual(await warned(),[[0],[1]],'Only the warning from this time goes');await app.reset();return {described};
  });
  await check('Barlow and Big Shoulders are served with the page and draw the text',async()=>{
    const fonts=await page.evaluate(async()=>{await document.fonts.ready;return {loaded:[...document.fonts].filter(font=>font.status==='loaded').map(font=>`${font.family.replaceAll('"','')} ${font.weight}`).sort(),body:getComputedStyle(document.body).fontFamily,heading:getComputedStyle(document.querySelector('h1')).fontFamily,figures:[...document.querySelectorAll('.tal')].filter(item=>!/^"?Barlow/.test(getComputedStyle(item).fontFamily)).map(item=>item.id||item.className)};});
    assert.match(fonts.body,/^"?Barlow/);assert.match(fonts.heading,/^"?Big Shoulders/);assert.deepEqual(fonts.figures,[],'Figures that change have equal widths only in Barlow');assert.deepEqual(fonts.loaded,['Barlow 400','Barlow 600','Barlow 700','Big Shoulders 600','Big Shoulders 700']);
    for(const name of ['Barlow-Regular.woff2','Barlow-SemiBold.woff2','Barlow-Bold.woff2','BigShouldersText-SemiBold.woff2','BigShouldersText-Bold.woff2','OFL-Barlow.txt','OFL-BigShoulders.txt']){const answer=await fetch(new URL(`fonts/${name}`,baseURL));assert.equal(answer.status,200,name);assert.deepEqual(Buffer.from(await answer.arrayBuffer()),await readFile(join(ROOT,'web/fonts',name)),name);}
    return fonts;
  });
  await page.close();
}
