import test from "node:test";
import assert from "node:assert/strict";
import {newJob,run} from "../src/core/runner.js";
import {preferences} from "../src/core/preferences.js";
import {createNative,makeBatch,managerIssueKey} from "../src/core/native.js";
import {resolveBatch} from "../src/core/host.js";
import {extract} from "../src/core/links.js";
import {directReady,exportText} from "../src/core/jdownloader.js";
import {pendingSummary,selected,translate} from "../src/ui/files.js";
import {transferProblem} from "../src/ui/manager.js";
import {msg,textFor} from "../src/core/i18n.js";

const part=n=>"Demo.part"+String(n).padStart(3,"0")+".rar";
const page=n=>"https://fuckingfast.co/volume"+n+"#"+part(n);
const url=n=>"https://dl.fuckingfast.co/dl/mock-"+n;
const item=n=>({name:part(n),page:page(n),checked:true,state:"waiting"});
const ready=n=>({...item(n),direct:url(n),state:"ready"});
const job=()=>newJob(new URL("https://fitgirl-repacks.site/example/"),preferences({manager:true,auto:true}));
const noop=()=>{};

// Run the production queue and native port code. Only host responses,
// operating-system APIs and timer durations are replaced.
function accelerate(t){
  const real=setTimeout,delays=[];
  t.mock.method(globalThis,"setTimeout",(fn,ms,...args)=>{
    if(ms<=6000){delays.push(ms);return setImmediate(fn,...args);}
    return real(fn,ms,...args);
  });
  return delays;
}
function bridge(t,reject){
  const original=globalThis.chrome;
  t.after(()=>{if(original===undefined)delete globalThis.chrome;else globalThis.chrome=original;});
  const adds=[],rows=[],session={};
  const event=()=>({addListener(fn){this.fn=fn;},removeListener(){this.fn=null;}});
  globalThis.chrome={
    runtime:{connectNative:()=>({
      onMessage:event(),onDisconnect:event(),disconnect:noop,
      postMessage(request){
        const command=structuredClone(request);
        let reply;
        if(command.type==="add"){
          adds.push(command);
          if(reject)reply={ok:false,error:"Rejected",...reject};
          else rows.push({batch:command.batch,count:command.files.length,state:"Queued"});
        }
        const result={progress:rows,batches:rows.map(row=>row.batch),renew:[],pending:false};
        queueMicrotask(()=>this.onMessage.fn(structuredClone(reply || {ok:true,result})));
      }
    })},
    storage:{session:{set:async patch=>Object.assign(session,structuredClone(patch))},local:{set:noop,remove:noop}}
  };
  return {native:createNative(),adds,session};
}

for(const count of [150,173,300]){
  test("FitGirl "+count+" parts recover from a burst of failures and submit one exact batch",async t=>{
    const delays=accelerate(t);
    const {native,adds,session}=bridge(t);
    const current=job(),alerts=[],checks=new Map(),cooldowns=[];
    const links=Array.from({length:count},(_,i)=>'<a href="'+page(i+1)+'">part</a>').join("");
    const article='<article><h1>Demo</h1><div class="entry-content">'+links+'</div></article>';
    t.mock.method(globalThis,"fetch",async input=>{
      if(String(input)===current.url)return Object.defineProperty(new Response(article),"url",{value:current.url});
      const n=Number(new URL(input).pathname.slice("/volume".length));
      checks.set(n,(checks.get(n)||0)+1);
      if(checks.get(n)===1){
        if(n>=21 && n<=23)return new Response(null,{status:503});
        if(n===77)return new Response(null,{status:429,headers:{"Retry-After":"2"}});
      }
      return new Response(null,{headers:{"HX-Redirect":url(n)}});
    });
    const control={signal:new AbortController().signal,native,monitor:{notify:(...args)=>alerts.push(args)}};
    await run(current,{type:"start"},control,noop,()=>{
      if(current.detail?.key==="ffCooldown")cooldowns.push(current.detail.args[0]);
    });
    assert.equal(current.phase,"sent");
    assert.equal(current.submitted,true);
    assert.equal(adds.length,1);
    assert.equal(adds[0].files.length,count);
    assert.equal(session.nativeProgress[0].count,count);
    assert.equal(alerts.length,1);
    assert.deepEqual(cooldowns,[5,2]);
    assert.ok(delays.includes(5000) && delays.includes(2000));
    for(let n=1;n<=count;n++){
      assert.equal(adds[0].files[n-1].name,part(n));
      assert.deepEqual(adds[0].files[n-1].sources,[url(n)]);
      assert.equal(checks.get(n),[21,22,23,77].includes(n)?2:1);
    }
  });
}

test("A host challenge identifies the first affected part and the untouched tail. No batch is sent",async t=>{
  accelerate(t);
  const current=job(),{native,adds}=bridge(t);
  current.items=Array.from({length:150},(_,i)=>i<99?ready(i+1):item(i+1));
  for(const entry of current.items)entry.preferred=true;
  const fetch=t.mock.method(globalThis,"fetch",async()=>new Response(null,{status:403}));
  await run(current,{type:"retry"},{signal:new AbortController().signal,native},noop,noop);
  assert.equal(fetch.mock.callCount(),1);
  assert.equal(current.phase,"partialJob");
  assert.equal(adds.length,0);
  const summary=pendingSummary(current.items,current.deferredReason);
  assert.match(summary,/Demo\.part100\.rar/);
  assert.match(summary,/50/);
  assert.match(summary,/FuckingFast/);
  assert.equal(selected(current.items,"readyOnly").length,99);
  assert.throws(()=>makeBatch(current,current.items,"direct"),{code:"firstMissing"});
});

test("Long or repeated rate limits and user cancellation never trigger an automatic request loop",async t=>{
  accelerate(t);
  for(const [header,expected] of [["3600",1],["1",2]]){
    const fetch=t.mock.method(globalThis,"fetch",async()=>new Response(null,{status:429,headers:{"Retry-After":header}}));
    const stop=await resolveBatch([item(1),item(2)],new AbortController().signal,noop);
    assert.equal(fetch.mock.callCount(),expected);
    assert.equal(stop.state,"limited");
    fetch.mock.restore();
  }
  const control=new AbortController();
  const fetch=t.mock.method(globalThis,"fetch",async()=>new Response(null,{status:429,headers:{"Retry-After":"2"}}));
  await assert.rejects(resolveBatch([item(1),item(2)],control.signal,noop,undefined,delay=>{
    if(delay)control.abort();
  }),{name:"AbortError"});
  assert.equal(fetch.mock.callCount(),1);
});

test("A failed mirror list identifies the host without exposing a paste key",async t=>{
  const secret="A".repeat(40);
  const html='<article><div class="entry-content"><a href="'+page(1)+'">part</a>'+
    '<a href="https://paste.fitgirl-repacks.site/?0123456789abcdef#'+secret+'">FileKeeper</a></div></article>';
  t.mock.method(globalThis,"fetch",async()=>new Response(null,{status:503}));
  const result=await extract(new URL(job().url),new AbortController().signal,noop,html);
  const message=translate(structuredClone(result.warnings[0]));
  assert.equal(result.listFailure,true);
  assert.match(message,/FileKeeper.*503/);
  assert.ok(!message.includes(secret));
});

test("Stale, mismatched or duplicate links cannot masquerade as a complete native batch",()=>{
  const items=[ready(1),{...ready(2),direct:"https://other.invalid/resolved"},ready(3)];
  assert.equal(directReady(items[1]),false);
  assert.match(pendingSummary(items),/part002/);
  assert.deepEqual(selected(items,"readyOnly"),[items[0],items[2]]);
  assert.throws(()=>exportText(items,"direct"),/part002/);
  assert.throws(()=>makeBatch(job(),items,"direct"),/part002/);
  assert.throws(()=>makeBatch(job(),[ready(1),{...ready(2),direct:url(1)}],"direct"),/part001.*part002/);
  assert.throws(()=>makeBatch(job(),[ready(1),{...ready(2),name:part(1)}],"direct"),/part001/);
  assert.throws(()=>makeBatch(job(),[{...ready(1),name:""}],"direct"),{code:"managerFileProblem"});
});

test("Definite native refusal points to the precise file, re-enables sending and survives Gecko structured cloning",async t=>{
  const {native,adds}=bridge(t,{reason:"FileType",index:137});
  const current=job();
  const items=Array.from({length:150},(_,i)=>ready(i+1));
  await assert.rejects(native.submit(current,items,"direct",async()=>{current.submitted=true;}),error=>{
    const reply=structuredClone({ok:false,detail:error.detail});
    assert.match(translate(reply.detail),/137.*150.*Demo\.part137\.rar/);
    assert.doesNotMatch(translate(reply.detail),/https:|\[object Object\]/);
    return true;
  });
  assert.equal(adds.length,1);
  assert.equal(current.submitted,false);
  assert.equal(current.nativeBatch,undefined);
  assert.deepEqual(structuredClone(msg("badUrl")),{key:"badUrl",args:[]});
});

test("Known Manager failure codes have three translations and show the failure count and recovery action",()=>{
  for(const code of ["FileName","FileType","MissingSource","Duplicate","InvalidLink","InvalidTorrent",
    "UnsafeTorrent","TorrentMismatch","MissingTorrent","Host","NoPeers","Disk","QueueFull","InvalidBatch",
    "Schedule","Integrity","Network"]){
    const key=managerIssueKey(code);
    for(const lang of ["fr","en","ar"])assert.ok(textFor(lang,key));
    assert.ok(transferProblem({issueCode:code}));
  }
  assert.equal(managerIssueKey("toString"),null);
  assert.match(transferProblem({failed:2,count:150,issueCode:"Host",issue:"HTTP 404"}),/2.*150.*HTTP 404/);
  assert.match(transferProblem({failed:2,count:150,issueCode:"Disk",issueIndex:149,issueName:part(149)}),/149.*Demo\.part149\.rar/);
  assert.match(transferProblem({issueCode:"Schedule",issue:"Scheduled from 08:00"}),/08:00/);
  assert.equal(transferProblem({issueCode:"Unknown",issue:"Local metadata missing"}),"Local metadata missing");
  assert.doesNotMatch(transferProblem({state:"Failed",issue:"https://example.invalid/token"}),/token/);
  assert.equal(transferProblem({state:"Downloading"}),"");
});
