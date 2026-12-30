import assert from 'node:assert/strict';
import { join } from 'node:path';

// The page is a way with three stops, the review has tabs, and an image row keeps its actions behind Fler val.
// A person goes to the right place before every action. These locators do the same, with real clicks.
const ACTIONS=new Set(['click','fill','focus','check','uncheck','selectOption','press','hover','dispatchEvent','scrollIntoViewIfNeeded','boundingBox','screenshot']);
const CHAINS=new Set(['locator','getByRole','getByText','nth','first','last','filter']);

export class Workspace {
  constructor(page,out){this.page=page;this.out=out;}
  wrap(locator){
    return new Proxy(locator,{get:(target,key)=>{
      const value=target[key];if(typeof value!=='function')return value;
      if(CHAINS.has(key))return (...args)=>this.wrap(key==='getByRole'?target.getByRole(args[0],{includeHidden:true,...args[1]}):value.apply(target,args));
      if(ACTIONS.has(key))return async(...args)=>{await this.open(target);return value.apply(target,args);};
      return value.bind(target);
    }});
  }
  id(value){return this.wrap(this.page.locator(`#${value}`));}
  button(name){return this.wrap(this.page.getByRole('button',{name,exact:true,includeHidden:true}));}
  async open(locator){
    const place=await locator.evaluate(node=>({step:node.closest('[data-step]')?.dataset.step??node.dataset.foot??null,tab:node.closest('[data-panel]')?.dataset.panel??null,row:node.closest('.image-actions')?.closest('li').dataset.id??null}));
    if(place.step&&place.step!=='annotate')await this.go(place.step);
    if(place.tab)await this.tab(place.tab);
    if(place.row){const row=this.page.locator(`#image-list li[data-id="${place.row}"]`);if(!await row.evaluate(node=>node.classList.contains('opp')))await row.locator('.fler').click();}
  }
  step(){return this.page.evaluate(()=>document.querySelector('[data-step]:not([hidden])').dataset.step);}
  async go(stop){if(await this.step()!==stop)await this.page.locator(`[data-stop="${stop}"] button`).click();}
  async tab(name){const tab=this.page.locator(`#tab-${name}`);if(await tab.getAttribute('aria-selected')!=='true')await tab.click();}
  async ready(){await this.id('start-recording').waitFor();}
  // Runs an action and answers every question the page asks meanwhile. Returns each question as title and text.
  async asked(answer,action){
    const asked=[];let done=false;
    const watch=(async()=>{for(;;){
      const last=done,text=await this.page.evaluate(()=>{const box=document.querySelector('#question');return box.open?`${document.querySelector('#question-title').textContent} ${document.querySelector('#question-text').textContent}`:null;});
      if(text!==null){asked.push(text);await this.page.locator(answer?'#question-go':'#question-stay').click();await this.page.evaluate(()=>new Promise(done=>setTimeout(done)));continue;}
      if(last)return;await new Promise(next=>setTimeout(next,20));
    }})();
    try{await action();}finally{done=true;await watch;}
    return asked;
  }
  async reset(){await this.asked(true,()=>this.id('reset-work').click());}
  async pick(files){await this.asked(true,()=>this.id('import-video').setInputFiles(files));}
  async import(path){await this.pick(path);await this.page.waitForFunction(()=>!document.querySelector('#export-video').disabled&&document.querySelector('#review-canvas').width>0);await this.go('review');}
  async number(id,value){await this.id(id).fill(String(value));await this.id(id).dispatchEvent('change');}
  async export(name){await this.id('export-video').click();await this.page.waitForFunction(()=>!document.querySelector('#download-video').disabled,{},{timeout:20000});const download=this.page.waitForEvent('download',{timeout:10000});await this.id('download-video').click();const file=await download;assert.equal(await file.failure(),null);const path=join(this.out,name||file.suggestedFilename());await file.saveAs(path);return path;}
  failed(){return this.page.evaluate(()=>document.querySelector('#status-row').classList.contains('f')&&!document.querySelector('#status-error').hidden);}
  // The kind is a pair of radio buttons drawn as one control; a person clicks the label.
  async coverKind(kind){await this.tab('cover');await this.page.locator(`label:has(input[name="cover-kind"][value="${kind}"])`).click();assert.equal(await this.coverKindValue(),kind);}
  coverKindValue(){return this.page.evaluate(()=>document.querySelector('input[name="cover-kind"]:checked').value);}
  async tool(name){await this.page.locator(`#annotation-tools button[data-tool="${name}"]`).click();}
  // Choosing a marked time moves the playhead there and shows its actions.
  async marker(place){await this.go('review');await this.tab('image');await this.page.locator(`#marker-list .chip[data-index="${place-1}"]`).click();await this.page.waitForFunction(()=>!document.querySelector('#source-video').seeking);}
  markers(){return this.page.evaluate(()=>[...document.querySelectorAll('#marker-list .chip')].map(chip=>chip.getAttribute('aria-label').replace(/, (ingen bild än|bild \d+)$/,'')));}
}
