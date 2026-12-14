const {test} = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require.resolve('../viewer-memory.js'), 'utf8');
function fixture(auto, group) {
  const qualities = ['720p60', '360p', '160p'].map(group => ({group}));
  const player = {
    auto, group, getQualities: () => qualities,
    getQuality() {return {group:this.group}},
    isAutoQualityMode() {return this.auto},
    setQuality(q) {this.group=q.group; this.auto=false},
    setAutoQualityMode(value) {this.auto=value}
  };
  const video = {parentElement:{__reactFiber$test:{memoizedProps:{mediaPlayerInstance:player}}}};
  const attrs = new Map();
  const document = {
    documentElement:{getAttribute:k=>attrs.get(k)??null,setAttribute:(k,v)=>attrs.set(k,v),removeAttribute:k=>attrs.delete(k)},
    dispatchEvent(){}, querySelector:()=>video
  };
  const apply = vm.runInNewContext(source,{window:{},location:{hostname:'www.twitch.tv'},document,Event});
  return {player,apply,attrs,qualities};
}
test('multi, focus, restore and single retain manual or automatic quality',()=>{
  for (const auto of [true,false]) {
    const {player,apply,attrs} = fixture(auto,'720p60');
    apply(100,true); apply(100,true);
    assert.equal(player.group,'160p');
    apply(150,false);
    assert.equal(player.auto,auto);
    if(!auto) assert.equal(player.group,'720p60');
    assert.equal(attrs.get('data-twitchpin-chat-limit'),'150');
    apply(150,true); apply(0,false);
    assert.equal(attrs.size,0);
    assert.equal(player.auto,auto);
  }
});
test('lower manual quality and missing low bitrate streams remain untouched',()=>{
  const {player,apply,qualities} = fixture(false,'160p');
  apply(100,true);
  assert.equal(player.group,'160p');
  qualities.length=2;
  player.group='720p60';
  apply(100,true);
  assert.equal(player.group,'720p60');
});
test('bundled 7TV temporary limit respects lower preferences, FFZ and cleanup',()=>{
  const bundle=fs.readFileSync(require.resolve('../Extensions/7TV/chunks/modules-CQe-0wTT.js'),'utf8');
  const start=bundle.indexOf('function lI(){if(NF)return;let e=f(`chat.scrollback.enabled`)');
  assert.ok(start>=0);
  const context={NF:false,limit:100,enabled:false,size:150,ffz:false,s:{},P:fn=>{fn();return ()=>{}},w:fn=>fn(),Z(){},Si(){},sI(){},cI(){}};
  vm.runInNewContext(`
    const document={documentElement:{getAttribute:()=>limit},addEventListener:(k,fn)=>globalThis.notify=fn,removeEventListener:(k,fn)=>{if(fn===notify)globalThis.notify=null}};
    const f=k=>({get value(){return k.endsWith('enabled')?enabled:size}}),hr=()=>ffz,oI=(on,n)=>globalThis.result=on?n:0;
    ${bundle.slice(start,bundle.indexOf('function uI()',start))}
    lI();`,context);
  assert.equal(context.result,100);
  context.enabled=true; context.limit=300; context.notify();
  assert.equal(context.result,150);
  context.limit=null; context.enabled=false; context.notify();
  assert.equal(context.result,0);
  context.ffz=true; context.limit=100; context.notify();
  assert.equal(context.result,0);
  context.zF();
  assert.equal(context.notify,null);
});

test('7TV chat images switch both ways, keep other providers and fall back on error',()=>{
  const bundle=fs.readFileSync(require.resolve('../Extensions/7TV/chunks/dom.svelte-BoLy2yUr.js'),'utf8');
  const start=bundle.indexOf('const tpSources=new WeakMap()');
  assert.ok(start>=0);
  const images=[];
  let freeze=true,refresh;
  const document={documentElement:{getAttribute:()=>freeze?'1':null},querySelectorAll:()=>images,addEventListener:(k,fn)=>refresh=fn};
  const paint=vm.runInNewContext(bundle.slice(start,bundle.indexOf('function Km(',start))+';tpEmote',{document});
  const original='https://cdn.7tv.app/emote/id/1x.webp 1x, https://cdn.7tv.app/emote/id/2x.webp 2x';
  const data={host:{files:[1,2].map(n=>({name:n+'x.webp',static_name:n+'x_static.webp'}))}};
  const img={addEventListener(k,fn){this.fail=fn}};
  images.push(img);
  paint(img,{data,provider:'7TV'},original);
  assert.equal(img.srcset,original.replaceAll('x.webp','x_static.webp'));
  freeze=false;refresh();assert.equal(img.srcset,original);
  freeze=true;refresh();img.fail();assert.equal(img.srcset,original);
  paint(img,{data,provider:'PLATFORM'},original);refresh();assert.equal(img.srcset,original);
});
