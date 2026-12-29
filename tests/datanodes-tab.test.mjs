import test from "node:test";
import assert from "node:assert/strict";
import {setImmediate as flush} from "node:timers/promises";
import {followFreeButton} from "../src/core/datanodes-tab.js";
import {parseMarkup} from "../src/core/markup.js";

const name="Demo.part01.rar",page="https://datanodes.to/sample123/"+name;
const landing="https://datanodes.to/download?f=opaque_123=";
const nonce="test-watch";
const free='<button id="method_free" type="submit" name="method_free" disabled>Free download</button>';
const final='<button id="downloadbtn" type="submit">Download</button>';
const form='<form id="downloadForm" method="post" action="https://datanodes.to/download">'+
  '<input type="hidden" name="op" value="download1"><input type="hidden" name="id" value="sample123">'+
  '<input type="hidden" name="fname" value="'+name+'">'+free+'</form>';
const download='<button type="button" data-dl-free><span>Télécharger gratuitement</span></button>';
const lanes='<main class="page page-dl">'+
  '<h1 class="dl-fname"><span aria-hidden="true">Demo…rar</span><span class="sr-only">'+name+'</span></h1>'+
  '<button type="button" class="vbadge">Vérifié</button>'+
  '<div class="ad"><button type="button">Télécharger gratuitement</button></div>'+
  '<div class="dl-slot-lanes"><div class="dl-cd"><section class="dl-lanes">'+
  '<div class="dl-lane dl-lane-prem"><div class="dl-lane-act"><a href="/premium">Premium</a></div></div>'+
  '<div class="dl-lane"><div class="dl-lane-act">'+download+'</div></div>'+
  '</section></div></div></main>';

// Use the extension's inert DOM for form selectors and events. Only browser
// layout, the mutation notification and the worker response are simulated.
function tab(t,html=form,{url=page,reply={ok:true,data:true},lifetime=900000,expected=name}={}){
  t.mock.timers.enable({apis:["Date","setTimeout"],now:10000});
  const tree=parseMarkup('<input name="fname" value="unrelated">'+html);
  const document=tree.ownerDocument,window=document.defaultView;
  const requests=[],clicked=[];
  let changed;
  function attach(){
    for(const f of tree.querySelectorAll("form")){
      Object.assign(f,{method:f.getAttribute("method"),action:f.getAttribute("action"),target:f.getAttribute("target")});
    }
    for(const b of tree.querySelectorAll("button,a")){
      Object.assign(b,{form:b.closest("form"),getClientRects:()=>[{}],checkVisibility:()=>true,
        click(){clicked.push(b);b.dispatchEvent(new window.Event("click",{bubbles:true}));}});
    }
  }
  attach();
  class MutationObserver {
    constructor(fn){this.callback=fn;}
    observe(){changed=this.callback;}
    disconnect(){changed=undefined;}
  }
  const chrome={runtime:{sendMessage:async message=>{requests.push(message);return reply;}}};
  for(const [key,value] of Object.entries({window,top:window,location:new URL(url),document,chrome,MutationObserver,
    getComputedStyle:()=>({pointerEvents:"auto"})})){
    const prior=Object.getOwnPropertyDescriptor(globalThis,key);
    Object.defineProperty(globalThis,key,{value,configurable:true});
    t.after(()=>prior?Object.defineProperty(globalThis,key,prior):delete globalThis[key]);
  }
  const button=tree.querySelector("[data-dl-free]") || tree.querySelector("button");
  return {button,tree,requests,clicked,clicks:()=>clicked.length,start:()=>followFreeButton(page,expected,nonce,Date.now()+lifetime),
    replace:markup=>{tree.innerHTML=markup;attach();void changed?.();},
    change:()=>{void changed?.();},tick:async ms=>{t.mock.timers.tick(ms);await flush();},
    manual:(type,target=button)=>target.dispatchEvent(new window.Event(type,{bubbles:true}))};
}

test("DataNodes waits for the real free button to become enabled, then asks and clicks once",async t=>{
  const tabState=tab(t);
  tabState.start();
  await tabState.tick(6500);
  assert.equal(tabState.button.disabled,true);
  assert.deepEqual(tabState.requests,[]);
  tabState.button.disabled=false;
  tabState.change();
  tabState.change();
  await tabState.tick(10000);
  assert.deepEqual(tabState.requests,[{type:"dnStep",nonce,step:"download1"}]);
  assert.equal(tabState.clicks(),1);
});

test("the second DataNodes form respects the countdown even when its button is enabled early",async t=>{
  const s=tab(t,form.replace("download1","download2").replace(free,final),{url:landing});
  s.start();
  await s.tick(4999);
  s.change();
  assert.deepEqual(s.requests,[]);
  await s.tick(1);
  assert.deepEqual(s.requests,[{type:"dnStep",nonce,step:"download2"}]);
  assert.equal(s.clicks(),1);
});

test("the form-free second page selects only the exact free lane after five seconds",async t=>{
  // The worker grants step 2 only after step 1 was approved in this tab.
  const expected="Café.part01.rar";
  const s=tab(t,lanes.replace(name,expected.normalize("NFD")),{url:landing,expected});
  s.start();
  await s.tick(4999);
  s.change();
  assert.deepEqual(s.requests,[]);
  await s.tick(1);
  s.change();
  await s.tick(6000);
  assert.deepEqual(s.requests,[{type:"dnStep",nonce,step:"download2"}]);
  assert.equal(s.clicks(),1);
  assert.equal(s.clicked[0],s.button);
});

test("short DataNodes titles and a visibility transition without a DOM mutation",async t=>{
  const html=lanes.replace(/<h1.*?<\/h1>/,'<h1 class="dl-fname">'+name+'</h1>');
  const s=tab(t,html,{url:landing});
  s.button.checkVisibility=()=>false;
  s.start();
  await s.tick(5100);
  assert.equal(s.requests.length,0);
  s.button.checkVisibility=()=>true;
  await s.tick(500);
  await s.tick(1500);
  assert.deepEqual(s.requests,[{type:"dnStep",nonce,step:"download2"}]);
  assert.equal(s.clicks(),1);
});

test("replacing the first form in place starts a fresh second-step countdown",async t=>{
  const s=tab(t,form,{url:landing});
  s.start();
  await s.tick(6000);
  s.button.disabled=false;
  s.change();
  await flush();
  assert.equal(s.clicked[0],s.button);
  s.replace(lanes);
  await s.tick(4999);
  s.change();
  assert.equal(s.requests.length,1);
  await s.tick(1);
  s.change();
  await flush();
  assert.deepEqual(s.requests.map(m=>m.step),["download1","download2"]);
  assert.equal(s.clicks(),2);
  assert.equal(s.clicked[1],s.tree.querySelector("[data-dl-free]"));
});

test("a disabled second-step button waits for the host past the minimum countdown",async t=>{
  const s=tab(t,lanes,{url:landing});
  s.button.disabled=true;
  s.start();
  await s.tick(9000);
  assert.deepEqual(s.requests,[]);
  s.button.disabled=false;
  s.change();
  s.change();
  await flush();
  assert.equal(s.clicks(),1);
  assert.equal(s.clicked[0],s.button);
});

for(const reason of ["worker refusal","manual click","changed name","replaced button","disabled button"]){
  test("form-free DataNodes approval stops on "+reason,async t=>{
    const approval=Promise.withResolvers();
    const s=tab(t,lanes,{url:landing,reply:approval.promise});
    s.start();
    await s.tick(5000);
    assert.deepEqual(s.requests,[{type:"dnStep",nonce,step:"download2"}]);
    if(reason==="manual click")s.manual("click",s.button.querySelector("span"));
    if(reason==="changed name")s.tree.querySelector(".sr-only").textContent="Demo.part02.rar";
    if(reason==="replaced button")s.replace(lanes);
    if(reason==="disabled button")s.button.disabled=true;
    approval.resolve({ok:true,data:reason!=="worker refusal"});
    await flush();
    s.change();
    await s.tick(6000);
    assert.equal(s.requests.length,1);
    assert.equal(s.clicks(),0);
  });
}

for(const [reason,html,url] of [
  ["only the verified badge and ad",lanes.replace(download,"")],
  ["different volume",lanes.replace(name,"Demo.part02.rar")],
  ["partial filename",lanes.replace(name,"extra-"+name)],
  ["two free buttons",lanes.replace(download,download+download)],
  ["duplicate file cards",lanes+lanes],
  ["hidden lane",lanes.replace(download,'<div hidden>'+download+'</div>')],
  ["disabled ancestor",lanes.replace(download,'<div aria-disabled="true">'+download+'</div>')],
  ["premium lane",lanes.replace('class="dl-lane"','class="dl-lane dl-lane-prem"')],
  ["unscoped free button",lanes.replace(download,"")+download],
  ["unrelated button",lanes.replace("data-dl-free","data-other")],
  ["wrong origin",lanes,"https://datanodes.to.example/download"],
  ["wrong page",lanes,"https://datanodes.to/premium"]
])test("the form-free second page ignores "+reason,async t=>{
  const s=tab(t,html,{url:url??landing});
  s.start();
  await s.tick(6000);
  s.change();
  await flush();
  assert.deepEqual(s.requests,[]);
  assert.equal(s.clicks(),0);
});

for(const type of ["click","submit"])test("a manual "+type+" disarms the timer during worker approval",async t=>{
  const approval=Promise.withResolvers();
  const s=tab(t,form,{reply:approval.promise});
  s.start();
  s.button.disabled=false;
  s.change();
  assert.equal(s.requests.length,1);
  s.manual(type);
  approval.resolve({ok:true,data:true});
  await s.tick(6000);
  assert.equal(s.clicks(),0);
  assert.equal(s.requests.length,1);
});

test("worker refusal cannot activate a free download, including on subsequent mutations",async t=>{
  const s=tab(t,form,{reply:{ok:true,data:false}});
  s.button.disabled=false;
  s.start();
  await s.tick(5000);
  s.change();
  await flush();
  assert.equal(s.requests.length,1);
  assert.equal(s.clicks(),0);
});

test("a changed file identity invalidates an outstanding worker approval",async t=>{
  const s=tab(t);
  s.button.disabled=false;
  s.start();
  assert.equal(s.requests.length,1);
  s.button.form.querySelector('[name="id"]').value="another";
  await flush();
  assert.equal(s.clicks(),0);
});

for(const [reason,html,options] of [
  ["wrong ID",form.replace("sample123","other")],
  ["wrong filename",form.replace("part01","part02")],
  ["hidden control",form.replace(free,'<div hidden>'+free+'</div>')],
  ["conflicting submit buttons",form.replace(free,free+free)],
  ["multiple download forms",form+form],
  ["overridden destination",form.replace("<button",'<button formaction="https://other.example/"')],
  ["different landing page",form,{url:landing+"&other=1"}],
  ["expired watch",form,{lifetime:0}]
])test("DataNodes ignores "+reason,async t=>{
  const s=tab(t,html,options);
  s.button.disabled=false;
  s.start();
  s.change();
  await s.tick(10000);
  assert.deepEqual(s.requests,[]);
  assert.equal(s.clicks(),0);
});
