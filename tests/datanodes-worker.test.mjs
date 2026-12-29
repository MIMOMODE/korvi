import test from "node:test";
import assert from "node:assert/strict";
import {setImmediate as tick,setTimeout as wait} from "node:timers/promises";
import {preferences} from "../src/core/preferences.js";
import {newJob,run} from "../src/core/runner.js";
import {makeBatch} from "../src/core/native.js";

const root="https://datanodes.to/";
const signed="https://tunnel5.dlproxy.uk/download/"+"A_1-".repeat(32)+"?sig="+"Y".repeat(43);
const volume=i=>{
  const name="Demo.part00"+i+".rar",page=root+"sample"+i+"/"+name;
  return {name,page,mirrors:{datanodes:page},onlyMirror:"datanodes",checked:true,preferred:true,
    state:"missing",dnIssue:"dnVerify"};
};
function event(){
  const listeners=new Set();
  return {addListener:f=>listeners.add(f),hasListener:f=>listeners.has(f),removeListener:f=>listeners.delete(f),
    emit:(...args)=>{for(const listener of listeners)listener(...structuredClone(args));}};
}
function area(data){
  return {get:async()=>structuredClone(data),set:async patch=>Object.assign(data,structuredClone(patch)),
    remove:async key=>{delete data[key];},setAccessLevel:async()=>{}};
}

async function worker(t,{allowed=true,dnSend=false,count=1,restored=false,submitted=false,pauseFails=false,mixed=false,noMirror=false}={}){
  const prior=globalThis.chrome;
  t.after(()=>{globalThis.chrome=prior;});
  const settings=preferences({manager:true,auto:false,notifyStart:false,mirrors:mixed});
  const job={...newJob(new URL("https://fitgirl-repacks.site/demo/"),settings),title:"Demo",phase:"partialJob",
    items:Array.from({length:count},(_,i)=>volume(i+1)),packPicker:true,
    dnSendUntil:dnSend?Date.now()+900000:undefined,restored,submitted};
  if(mixed)for(const [i,part] of job.items.entries()){
    delete part.onlyMirror;
    part.page="https://fuckingfast.co/sample"+i;
    part.mirrors.filekeeper="https://filekeeper.net/sample"+i+"/"+part.name;
    if(i===1)Object.assign(part,{state:"ready",provider:"filekeeper",direct:"https://edge4.fetchio.cc/f/already?sig=old"});
  }
  if(noMirror)delete job.items.at(-1).mirrors.datanodes;
  const local={settings},session={current:job},tabs=[],adds=[],pauses=[],files=new Map();
  const extension="chrome-extension://mock/";
  let dispatch;
  const port={onMessage:event(),onDisconnect:event(),disconnect(){},postMessage(message){
    if(message.type==="add")adds.push(message);
    const result={renew:[],batches:adds.map(a=>a.batch),
      progress:adds.map(a=>({batch:a.batch,count:a.files.length,state:"Downloading",loaded:8192}))};
    queueMicrotask(()=>port.onMessage.emit({ok:true,result}));
  }};
  const downloads={onCreated:event(),onChanged:event(),
    search:async({id})=>structuredClone(files.has(id)?[files.get(id)]:[]),
    pause:async id=>{
      pauses.push(id);
      if(pauseFails)throw Error("Browser rejected pause");
      files.get(id).paused=true;
    },
    resume:async id=>{files.get(id).paused=false;},cancel:async id=>{files.get(id).state="interrupted";}};
  globalThis.chrome={
    runtime:{id:"mock",getURL:path=>extension+path,onInstalled:event(),onStartup:event(),
      onMessage:{addListener:fn=>{dispatch=fn;}},connectNative:()=>port},
    action:{setBadgeText(){},setBadgeBackgroundColor(){}},
    storage:{local:area(local),session:area(session)},permissions:{contains:async()=>allowed,onRemoved:event()},
    tabs:{onUpdated:event(),onRemoved:event(),create:async({url})=>{tabs.push(url);return {id:73,url};},
      get:async id=>({id,url:tabs.at(-1)}),
      update:async (id,{url})=>{assert.equal(id,73);tabs.push(url);return {id,url};}},
    scripting:{executeScript:async()=>[]},downloads
  };
  await import("../src/launch.js?test-dn="+job.id);
  const command=(type,patch={},sender={})=>new Promise(resolve=>dispatch({id:job.id,type,...patch},
    {id:"mock",url:extension+"index.html",...sender},resolve));
  const opened=(patch={})=>command("opened",{index:0,watch:true,...patch});
  const batch=(indices=job.items.map((_,i)=>i))=>command("send",{mode:"dnOnly",indices});
  const approve=async()=>{
    const {nonce,tabId,page}=session.current.watchDN;
    for(const step of ["download1","download2"]){
      const url=step==="download1"?page:root+"download?f=example";
      const reply=await command("dnStep",{nonce,step},{frameId:0,tab:{id:tabId},url});
      assert.equal(reply.data,true);
    }
  };
  const created=(patch={})=>{
    const item={id:files.size+1,filename:"C:\\Downloads\\"+job.items[0].name,url:signed,finalUrl:signed,
      referrer:root,incognito:false,paused:false,state:"in_progress",danger:"safe",mime:"application/x-rar-compressed",
      totalBytes:524288000,startTime:new Date().toISOString(),...patch};
    files.set(item.id,item);
    downloads.onCreated.emit(item);
    return item;
  };
  const flush=async()=>{await tick();await command("init");};
  const part=n=>{
    const url=signed.replaceAll("A_1-","A_"+n+"-");
    return created({filename:volume(n).name,url,finalUrl:url});
  };
  return {opened,batch,approve,part,created,command,flush,changed:downloads.onChanged,removed:chrome.tabs.onRemoved,session,local,tabs,adds,pauses};
}

test("pasting three DataNodes pages waits for Start and sends one manager batch only after all receipts",async t=>{
  const w=await worker(t);
  const pages=[1,2,3].map(n=>root+"sample"+n+"/Sample-"+n+".zip");
  const urls=pages.join("\n");
  assert.equal((await w.command("dnList",{urls})).ok,false);
  assert.ok((await w.command("reset")).ok);
  assert.ok((await w.command("dnList",{urls})).ok);
  const {id,title,phase}=w.session.current;
  assert.equal(phase,"choosing");
  assert.equal(title,"Sample-1.zip +2");
  assert.equal((await w.command("send",{id,mode:"direct"})).ok,false);
  assert.deepEqual(w.tabs,[]);
  assert.deepEqual(w.adds,[]);
  assert.ok((await w.command("send",{id,mode:"dnOnly",indices:[0,1,2]})).ok);
  for(let n=1;n<=3;n++){
    assert.equal(w.tabs.at(-1),pages[n-1]);
    assert.equal(w.adds.length,0);
    await w.approve();
    const name="Sample-"+n+".zip";
    const url="https://node42.datanodes.to:8443/d/"+String(n).repeat(72)+"/"+name;
    w.created({filename:n===1?"Sample-1 (4).zip":name,url,finalUrl:url,mime:"application/x-zip-compressed",totalBytes:8388608});
    await w.flush();
  }
  for(let i=0;i<100 && w.session.current.phase!=="sent";i++)await wait(10);
  assert.equal(w.session.current.phase,"sent");
  assert.deepEqual(w.pauses,[1,2,3]);
  assert.equal(w.adds.length,1);
  assert.equal(w.adds[0].title,title);
  assert.ok(w.adds[0].files.every(f=>f.sources.length===1 && new URL(f.sources[0]).port==="8443"));
  assert.deepEqual(w.adds[0].files.map(f=>[f.dataNodes,f.fileKeeper,f.page]),pages.map(page=>[page,null,null]));
  assert.doesNotMatch(JSON.stringify(w.local),/Sample-|dlproxy|datanodes\.to/);
});

test("a fast named DataNodes node receipt can finish during the explicit batch, never before it",async t=>{
  const w=await worker(t,{count:3});
  await w.batch();
  await w.approve();
  const url=root.replace("://","://node42.")+"d/"+"m".repeat(72)+"/"+volume(1).name;
  const record=w.created({filename:"Demo.part001 (1).rar",url,finalUrl:url,exists:true,bytesReceived:8388608,
    totalBytes:8388608,state:"complete",startTime:new Date(w.session.current.watchDN.requestedAt-1).toISOString()});
  w.changed.emit({id:record.id,state:{current:"complete"}});
  await w.flush();
  assert.equal(w.tabs.length,1);
  record.startTime=new Date().toISOString();
  w.changed.emit({id:record.id,state:{current:"complete"}});
  await w.flush();
  assert.equal(w.tabs.length,2);
  assert.equal(w.session.current.items[0].direct,url);
  assert.deepEqual(w.pauses,[]);
  assert.deepEqual(w.adds,[]);
});

test("a completed node file never overrides a browser warning or incomplete size",async t=>{
  for(const patch of [{danger:"uncommon"},{exists:false},{bytesReceived:99},{filename:"Different.rar"}]){
    await t.test(JSON.stringify(patch),async t=>{
      const w=await worker(t,{count:3});
      await w.batch();
      await w.approve();
      const url=root.replace("://","://node42.")+"d/"+"m".repeat(72)+"/"+volume(1).name;
      const item=w.created({url,finalUrl:url,exists:true,bytesReceived:8000,totalBytes:8000,state:"complete",...patch});
      w.changed.emit({id:item.id,state:{current:"complete"}});
      await w.flush();
      assert.equal(w.tabs.length,1);
      assert.equal(w.session.current.problem.key,"dnReceiptFailed");
      assert.ok(!w.session.current.watchDN);
      assert.deepEqual(w.adds,[]);
    });
  }
});

test("DataNodes only: one explicit Start, one reused tab, three pauses and one isolated native batch",async t=>{
  const w=await worker(t,{count:3,mixed:true});
  assert.ok((await w.batch()).ok);
  const seen=new Set(),sources=[];
  for(let n=1;n<=3;n++){
    assert.equal(w.tabs.length,n);
    assert.equal(w.tabs.at(-1),volume(n).page);
    const {nonce,tabId,index}=w.session.current.watchDN;
    assert.equal(index,n-1);
    assert.equal(tabId,73);
    assert.ok(!seen.has(nonce));
    seen.add(nonce);
    assert.equal((await w.opened({index:2})).ok,false);
    assert.equal((await w.batch()).ok,false);
    assert.equal(w.adds.length,0);
    await w.approve();
    const file=w.part(n);
    sources.push(file.url);
    w.changed.emit({id:file.id,filename:{current:file.filename}});
    await w.flush();
    assert.equal(w.pauses.length,n);
  }
  for(let i=0;i<100 && w.session.current.phase!=="sent";i++)await wait(10);
  assert.equal(w.session.current.phase,"sent");
  assert.deepEqual(w.pauses,[1,2,3]);
  assert.equal(w.adds.length,1);
  assert.deepEqual(w.adds[0].files.map(f=>[f.name,f.page,f.fileKeeper,f.dataNodes,f.sources]),
    sources.map((url,i)=>[volume(i+1).name,null,null,volume(i+1).page,[url]]));
  assert.doesNotMatch(JSON.stringify(w.local),/dlproxy|watchDN|datanodes\.to|filekeeper\.net|fetchio/);
});

test("DataNodes only refuses stale selections and never switches to another mirror",async t=>{
  for(const options of [{allowed:false},{restored:true},{submitted:true},{mixed:true,noMirror:true}]){
    await t.test(JSON.stringify(options),async t=>{
      const w=await worker(t,{count:3,...options});
      const job=w.session.current;
      assert.equal((await w.batch([0,2])).ok,false);
      if(options.mixed){
        assert.throws(()=>makeBatch(job,[job.items[1]],"dnOnly"),{code:"dnMismatch"});
      }
      assert.equal((await w.batch()).ok,false);
      assert.deepEqual(w.tabs,[]);
      assert.deepEqual(w.adds,[]);
    });
  }
});

test("DataNodes only stops safely after an interruption and never sends a partial batch",async t=>{
  for(const why of ["stop","closed","navigation","denied","pause","selection","foreign","update"]){
    await t.test(why,async t=>{
      const w=await worker(t,{count:3,pauseFails:why==="pause"});
      assert.ok((await w.batch()).ok);
      await w.approve();
      if(why==="stop")await w.command("stop");
      if(why==="closed")w.removed.emit(73);
      if(why==="selection")await w.command("select",{indices:[1],value:false});
      if(why==="navigation")chrome.tabs.get=async id=>({id,url:"https://example.org/"});
      if(why==="denied"){
        chrome.permissions.contains=async()=>false;
        chrome.permissions.onRemoved.emit({permissions:["downloads"]});
      }
      if(why==="update")chrome.tabs.update=async()=>{throw Error("Tab closed");};
      if(why==="foreign")w.created({url:"https://edge4.fetchio.cc/f/demo?sig=old",finalUrl:"https://edge4.fetchio.cc/f/demo?sig=old"});
      else w.part(1);
      await w.flush();
      assert.equal(w.tabs.length,1);
      assert.equal(w.adds.length,0);
      assert.equal(w.session.current.submitted,false);
      assert.ok(!w.session.current.watchDN);
    });
  }
});

test("DataNodes only processes exactly the non-adjacent checked parts, even with late events",async t=>{
  const w=await worker(t,{count:4,mixed:true});
  assert.ok((await w.command("select",{indices:[1,3],value:false})).ok);
  assert.ok((await w.batch([0,2])).ok);
  await w.approve();
  w.part(2);
  const first=w.part(1);
  await w.flush();
  w.changed.emit({id:first.id,filename:{current:first.filename}});
  w.part(4);
  await w.approve();
  const last=w.part(3);
  for(let i=0;i<100 && w.session.current.phase!=="sent";i++)await wait(10);
  assert.deepEqual(w.tabs,[volume(1).page,volume(3).page]);
  assert.deepEqual(w.pauses,[first.id,last.id]);
  assert.equal(w.adds.length,1);
  assert.deepEqual(w.adds[0].files.map(f=>f.name),[volume(1).name,volume(3).name]);
  assert.equal((await w.batch([0,2])).ok,false);
});

test("a generic referrer cannot claim a same-name download before the two volume checks",async t=>{
  const w=await worker(t,{count:3});
  assert.ok((await w.batch()).ok);
  w.part(1);
  await w.flush();
  assert.deepEqual(w.pauses,[]);
  await w.approve();
  const real=w.part(1);
  await w.flush();
  w.part(2);
  await w.flush();
  assert.deepEqual(w.pauses,[real.id]);
  assert.equal(w.session.current.watchDN.index,1);
  assert.deepEqual(w.adds,[]);
});

test("DataNodes watches the exact mirror, imports a late filename once and never sends without a pending Start",async t=>{
  const w=await worker(t);
  assert.equal((await w.opened({id:"stale"})).ok,false);
  assert.deepEqual(w.tabs,[]);
  assert.equal((await w.opened({url:"https://untrusted.example/"})).ok,true);
  assert.deepEqual(w.tabs,[volume(1).page]);
  assert.ok(w.session.current.watchDN);
  for(const patch of [{filename:volume(2).name},{referrer:"https://untrusted.example/"},{danger:"uncommon"},
    {state:"complete"},{startTime:new Date(Date.now()-100000).toISOString()}])w.created(patch);
  const item=w.created({filename:""});
  await w.flush();
  assert.deepEqual(w.pauses,[]);
  assert.ok(!w.session.current.items[0].direct);
  item.filename="C:\\Downloads\\Demo.part001 (1).rar";
  for(let i=0;i<2;i++)w.changed.emit({id:item.id,filename:{current:item.filename}});
  await w.flush();
  const current=w.session.current;
  assert.equal(current.items[0].direct,signed);
  assert.equal(current.items[0].provider,"datanodes");
  assert.equal(current.phase,"complete");
  assert.ok(!current.watchDN);
  assert.deepEqual(w.adds,[]);
  assert.doesNotMatch(JSON.stringify(w.local),/dlproxy|Downloads|datanodes\.to/);
});

test("DataNodes does not claim a transfer without permission or after resetting the job",async t=>{
  for(const allowed of [false,true])await t.test(allowed?"reset":"denied",async t=>{
    const w=await worker(t,{allowed,dnSend:true});
    await w.opened();
    if(allowed)assert.equal((await w.command("reset")).ok,true);
    assert.ok(!w.session.current?.watchDN);
    w.created();
    await w.flush();
    assert.deepEqual(w.pauses,[]);
    assert.deepEqual(w.adds,[]);
  });
});

test("closing an unrelated tab preserves the watch, closing the DataNodes tab disarms it",async t=>{
  const w=await worker(t,{dnSend:true});
  assert.equal((await w.opened()).ok,true);
  w.removed.emit(74,{isWindowClosing:false,windowId:5});
  await w.flush();
  assert.ok(w.session.current.watchDN);
  w.removed.emit(73,{isWindowClosing:false,windowId:5});
  await w.flush();
  assert.ok(!w.session.current.watchDN);
  w.created();
  await w.flush();
  assert.deepEqual(w.pauses,[]);
  assert.deepEqual(w.adds,[]);
});

test("a failed browser pause leaves the original running and cannot trigger a second transfer",async t=>{
  const w=await worker(t,{dnSend:true,pauseFails:true});
  assert.equal((await w.opened()).ok,true);
  const item=w.created();
  await w.flush();
  assert.deepEqual(w.pauses,[item.id]);
  assert.equal(item.paused,false);
  assert.equal(item.state,"in_progress");
  assert.equal(w.session.current.problem.key,"dnPause");
  assert.ok(!w.session.current.watchDN);
  assert.deepEqual(w.adds,[]);
  assert.notEqual(w.session.current.phase,"sent");
});

test("DataNodes never resubmits, sends an incomplete selection or silently starts a changed selection",async t=>{
  for(const [reason,options] of Object.entries({restored:{restored:true},submitted:{submitted:true},
    incomplete:{count:2},changed:{count:2}}))await t.test(reason,async t=>{
    const w=await worker(t,{dnSend:true,...options});
    await w.opened();
    if(reason==="changed")assert.equal((await w.command("select",{indices:[1],value:false})).ok,true);
    w.created();
    await w.flush();
    assert.deepEqual(w.adds,[]);
    assert.notEqual(w.session.current.phase,"sent");
  });
});

test("only the original top frame can request each DataNodes free step once",async t=>{
  const w=await worker(t);
  await w.opened();
  const {nonce}=w.session.current.watchDN;
  const request=(patch={},sender={})=>w.command("dnStep",{nonce,step:"download1",...patch},
    {frameId:0,tab:{id:73},url:root+"download?f=abc123",...sender}).then(r=>r.data);
  assert.equal(await request({nonce:"old"}),false);
  assert.equal(await request({},{tab:{id:74}}),false);
  assert.equal(await request({},{url:root+"premium"}),false);
  assert.equal(await request({},{frameId:1}),false);
  assert.equal(await request({step:"download2"}),false);
  assert.equal(await request(),true);
  assert.equal(await request(),false);
  assert.equal(await request({step:"download2"}),true);
  assert.equal(await request({step:"download2"}),false);
  assert.doesNotMatch(JSON.stringify(w.local),/abc123|watchDN/);
});

test("the pending start expires and a links-only retry drops it for the whole selection",async t=>{
  const w=await worker(t);
  const job=w.session.current;
  job.items.push({...volume(2),onlyMirror:undefined,direct:"https://dl.fuckingfast.co/dl/file2",state:"ready"});
  const control={signal:new AbortController().signal};
  const noop=()=>{};
  await run(job,{type:"send",mode:"direct"},control,noop,noop);
  assert.equal(job.phase,"partialJob");
  assert.ok(job.dnSendUntil>Date.now() && job.dnSendUntil<=Date.now()+900000);
  await run(job,{type:"retry"},control,noop,noop);
  assert.equal(job.dnSendUntil,undefined);
});

test("DataNodes continues one explicit Start when the final verified volume appears",async t=>{
  const w=await worker(t,{dnSend:true});
  assert.equal((await w.opened()).ok,true);
  const item=w.created({danger:"asyncScanning"});
  await w.flush();
  assert.deepEqual(w.pauses,[]);
  item.danger="safe";
  w.changed.emit({id:item.id,danger:{current:"safe"}});
  w.changed.emit({id:item.id,state:{current:"in_progress"}});
  for(let i=0;i<100 && w.session.current.phase!=="sent";i++)await wait(10);
  await w.flush();
  assert.deepEqual(w.pauses,[item.id]);
  assert.equal(w.adds.length,1);
  assert.equal(w.adds[0].files.length,1);
  assert.deepEqual(w.adds[0].files[0].sources,[signed]);
  assert.equal(w.adds[0].files[0].name,volume(1).name);
  assert.equal(w.session.current.nativeBatch,w.adds[0].batch);
  assert.equal(w.session.current.phase,"sent");
  assert.ok(!w.session.current.watchDN);
  assert.doesNotMatch(JSON.stringify(w.local),/dlproxy|Downloads|datanodes\.to/);
});
