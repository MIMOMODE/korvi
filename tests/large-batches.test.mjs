import test from "node:test";
import assert from "node:assert/strict";
import {newJob,run} from "../src/core/runner.js";
import {packGroups,prepareFitGirl,packName} from "../src/core/fitgirl.js";
import {applyPreferences,automaticReady,record,preferences} from "../src/core/preferences.js";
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

// The same multipart shape as the 2019 article without any live links.
function modernWarfareFiles(){
  const parts=(prefix,count,pad)=>Array.from({length:count},(_,i)=>
    prefix+".part"+String(i+1).padStart(pad,"0")+".rar");
  return [
    ...parts("Call_of_Duty_MW_2019_--_fitgirl-repacks.site_--_",145,3),
    "fg-optional-chinese-and-arabic.bin",
    ...["brazilian","french","german","italian","japanese","korean","mexican","polish","russian","spanish"]
      .flatMap(lang=>parts("fg-optional-"+lang,["korean","russian"].includes(lang)?5:4,1)),
    "setup-non-campaign-files-only.exe", ...parts("fg-optional-multiplayer-files",52,2),
    "fg-optional-bonus-content.bin"
  ];
}

function gameArticle(files,extra=""){
  return '<article><h1>Demo</h1><div class="entry-content">'+extra+
    files.map((name,i)=>'<a href="https://fuckingfast.co/volume'+i+'#'+name+'">part</a>').join("")+
    '</div></article>';
}

for(const all of [true,false]){
  test("Mixed FitGirl page prepares "+(all?"241 supported files":"only game and French")+
    " with no host requests until Start",async t=>{
    accelerate(t);
    const {native,adds}=bridge(t),current=job(),files=modernWarfareFiles();
    const control={signal:new AbortController().signal,native},visits=[];
    const html=gameArticle(files);
    t.mock.method(globalThis,"fetch",async input=>{
      if(String(input)===current.url)return Object.defineProperty(new Response(html),"url",{value:current.url});
      const n=Number(new URL(input).pathname.slice("/volume".length));
      visits.push(files[n]);
      return new Response(null,{headers:{"HX-Redirect":url(n)}});
    });
    await run(current,{type:"start",pickPacks:true},control,noop,noop);
    assert.equal(current.phase,"choosing");
    assert.equal(visits.length,0);
    assert.equal(adds.length,0);
    assert.deepEqual(current.excluded,["setup-non-campaign-files-only.exe"]);
    assert.equal(current.items.length,241);
    const groups=packGroups(current.items);
    assert.deepEqual(groups.map(g=>[g.type,g.indices.length,g.packs.size]),
      [["Jeu",145,0],["Langue",43,11],["DLC",0,0],["Option",53,2]]);
    const french=[...groups[1].packs.values()].find(p=>p.name.includes("french"));
    assert.equal(french.indices.length,4);
    if(!all)current.items.forEach((item,i)=>item.checked=item.type==="Jeu" || french.indices.includes(i));
    const expected=current.items.filter(i=>i.checked).map(i=>i.name);
    assert.equal(expected.length,all?241:149);
    await run(current,{type:"send",mode:"direct"},control,noop,noop);
    assert.deepEqual(visits,expected);
    assert.equal(current.phase,"sent");
    assert.equal(adds.length,1);
    assert.deepEqual(adds[0].files.map(f=>f.name),expected);
  });
}

test("Three identical inline lists avoid paste requests, but incomplete lists still request supplements",async t=>{
  const files=["Demo.part01.rar","Demo.part02.rar"];
  const pastes=["FuckingFast","FileKeeper","DataNodes"].map((key,i)=>
    '<a href="https://paste.fitgirl-repacks.site/?0123456789abcde'+i+'#'+"A".repeat(40)+'">'+key+'</a>').join("");
  const mirrors=files.flatMap((name,i)=>["filekeeper.net","datanodes.to"].map(host=>
    '<a href="https://'+host+'/name'+i+'/'+name+'">volume</a>'));
  const fetch=t.mock.method(globalThis,"fetch",async()=>new Response(null,{status:503}));
  const read=()=>extract(new URL(job().url),new AbortController().signal,noop,gameArticle(files,pastes+mirrors.join("")));
  const result=await read();
  assert.equal(fetch.mock.callCount(),0);
  assert.equal(result.listFailure,false);
  assert.equal(result.items.length,2);
  assert.ok(result.items.every(i=>i.mirrors.filekeeper && i.mirrors.datanodes));
  mirrors.pop();
  assert.equal((await read()).listFailure,true);
  assert.ok(fetch.mock.callCount()>0);
});

test("FitGirl classifies named DLC, optional languages, shared packs and multiplayer independently",()=>{
  const items=["Game_DLC_--_fitgirl-repacks.site_--_.part001.rar","fg-optional-dlc-expansion.bin",
    "fg-dlc-one.part1.rar","fg-dlc-one.part2.rar","fg-selective-multiplayer.bin",
    "fg-optional-chinese-and-arabic.bin","fg-optional-french.part1.rar","fg-optional-bonus-content.bin"].map(name=>({name}));
  applyPreferences(items,preferences({extras:false,packs:["ar"]}));
  assert.deepEqual(items.map(i=>i.type),["Jeu","DLC","DLC","DLC","Option","Langue","Langue","Option"]);
  assert.ok(items[5].checked && !items[6].checked && !items[4].checked);
  assert.equal(packGroups(items)[2].packs.size,2);
  const other={...job(),url:"https://dodi-repacks.site/demo/",items};
  prepareFitGirl(other);
  assert.equal(other.packPicker,undefined);
});

test("Battlefield's 58 standalone texture volumes can be omitted without losing the game",()=>{
  const prefix="Battlefield_6_";
  const items=["Battlefield_6_--_fitgirl-repacks.site_--_.part01.rar",
    ...Array.from({length:58},(_,i)=>prefix+"HD_Textures_Pack_--_fitgirl-repacks.site_--_.part"+String(i+1).padStart(2,"0")+".rar")
  ].map(name=>({name}));
  applyPreferences(items,preferences({extras:false}));
  const [game,,,options]=packGroups(items);
  assert.deepEqual(game.indices,[0]);
  assert.equal(options.packs.size,1);
  assert.equal(options.indices.length,58);
  assert.deepEqual(items.filter(i=>i.checked),[items[0]]);
  assert.equal(packName(items[1].name),"Battlefield 6 HD Textures Pack");
});

test("Host errors show a public provider and an actionable cause without server details",()=>{
  const item={state:"Failed",issueCode:"Host",issueHost:"FuckingFast",issue:"HTTP 403. secret https://a.test/"};
  assert.match(transferProblem(item),/FuckingFast HTTP 403/);
  assert.doesNotMatch(transferProblem(item),/secret|a\.test/);
  assert.doesNotMatch(transferProblem({...item,issueHost:"https://a.test/"}),/a\.test/);
  const html=transferProblem({...item,issue:"The host sent a web page instead of a file."});
  const range=transferProblem({...item,issue:"The host sent a different part of the file."});
  assert.notEqual(html,range);
});

test("Disabled mirror recovery never sends other mirror addresses to the desktop",()=>{
  const file={...ready(1),mirrors:{
    datanodes:"https://datanodes.to/code/"+part(1),
    filekeeper:"https://filekeeper.net/code/"+part(1)
  }};
  const current=job();
  assert.equal(makeBatch(current,[file],"direct").files[0].fileKeeper,file.mirrors.filekeeper);
  current.settings.mirrors=false;
  const selected=makeBatch(current,[file],"direct").files[0];
  assert.ok(!selected.dataNodes && !selected.fileKeeper && selected.page);
});

test("A failed supplementary mirror cannot block a fully resolved primary selection",async t=>{
  const extra='<a href="https://paste.fitgirl-repacks.site/?0123456789abcdef#'+"A".repeat(40)+'">FileKeeper</a>';
  t.mock.method(globalThis,"fetch",async()=>new Response(null,{status:503}));
  const current=job();
  const read=key=>extract(new URL(current.url),new AbortController().signal,noop,gameArticle([part(1)],extra.replace("FileKeeper",key)));
  for(const key of ["FileKeeper","FuckingFast"]){
    const result=await read(key);
    const candidate={...current,...result,items:[{...ready(1),preferred:true}]};
    assert.equal(automaticReady(candidate),key==="FileKeeper");
    candidate.items[0].direct=null;
    assert.equal(automaticReady(candidate),false);
  }
});

test("Restoring 300 unchecked volumes preserves exact part numbers and leaves new names alone",()=>{
  const current=job();
  current.items=Array.from({length:300},(_,i)=>item(i+1));
  applyPreferences(current.items,current.settings);
  for(const file of current.items)file.checked=false;
  const entry=JSON.parse(JSON.stringify(record(current)));
  assert.equal(entry.review,false);
  assert.equal(Object.keys(entry.overrides).length,1);
  assert.doesNotMatch(JSON.stringify(entry.overrides),/https:|fuckingfast/);
  const next=[...current.items.reverse(),item(301),{name:"Other.part001.rar"}];
  applyPreferences(next,current.settings,entry.overrides);
  assert.deepEqual(next.filter(i=>i.checked).map(i=>i.name),[part(301),"Other.part001.rar"]);
});

test("Selecting Links only or hitting a challenge never posts an incomplete mixed-page job",async t=>{
  accelerate(t);
  const {native,adds}=bridge(t),current=job(),control={signal:new AbortController().signal,native};
  current.settings.mirrors=false;
  const html=gameArticle([part(1),part(2),"fg-optional-french.bin"]);
  let blocked=true;
  t.mock.method(globalThis,"fetch",async input=>{
    if(String(input)===current.url)return Object.defineProperty(new Response(html),"url",{value:current.url});
    const n=Number(new URL(input).pathname.slice("/volume".length));
    return blocked && n===1?new Response(null,{status:403}):new Response(null,{headers:{"HX-Redirect":url(n)}});
  });
  await run(current,{type:"start",pickPacks:true},control,noop,noop);
  await run(current,{type:"send",mode:"direct"},control,noop,noop);
  assert.equal(current.phase,"partialJob");
  assert.equal(adds.length,0);
  blocked=false;
  await run(current,{type:"retry"},control,noop,noop);
  assert.equal(current.phase,"complete");
  assert.equal(adds.length,0);
  await run(current,{type:"send",mode:"direct"},control,noop,noop);
  assert.equal(adds.length,1);
});
