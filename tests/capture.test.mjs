import test from "node:test";
import assert from "node:assert/strict";
import {candidate,captureAccess,captureSettings,siteOrigins,getProofs,inspectTab,manualSource,mediaChoices,publicSource,ruleHost,validName}
  from "../src/core/capture.js";
import {captureWorker} from "../src/core/capture-worker.js";
import {browserHandoff,manualHandoff,recoverBrowser,ledgerPrefix} from "../src/core/handoff.js";

const source="https://cdn.files.example.test/archive.zip?temporary=secret";
const item={id:14,filename:"C:\\Downloads\\archive.zip",url:source,finalUrl:source,referrer:"https://www.example.test/",
  incognito:false,state:"in_progress",paused:false,danger:"safe",startTime:"2026-01-01T01:02:03.123Z",totalBytes:4194304};
const request={tabId:3,incognito:false,statusCode:200,method:"GET",url:source,initiator:item.referrer};
const authorized=[{host:"example.test",action:"default"}];
const optIn=captureSettings({watch:true,action:"korvi",rules:authorized});

test("all ordinary capture modules start off, with Ask as the initial browser choice",()=>{
  assert.deepEqual(captureSettings(),{watch:false,menu:false,media:false,youtube:true,onPage:false,pageSites:[],action:"ask",rules:[],types:[],min:0});
  assert.equal(candidate(item,captureSettings({watch:"false",action:"korvi"})),undefined);
  assert.equal(candidate(item,captureSettings({watch:true})),undefined);
  assert.equal(candidate(item,captureSettings({watch:true,rules:authorized})).action,"ask");
  const rules=[{host:"example.test",action:"browser"},{host:"Files.Example.test",action:"ask"}];
  const prefs=captureSettings({watch:true,action:"korvi",min:3,types:["zip"],rules});
  assert.equal(candidate(item,prefs).action,"ask");
  assert.equal(candidate({...item,totalBytes:1024},prefs),undefined);
  assert.equal(candidate({...item,totalBytes:-1},prefs),undefined);
  assert.equal(candidate({...item,filename:"other.pdf"},prefs),undefined);
  const at=host=>candidate({...item,url:"https://"+host+"/archive.zip",finalUrl:undefined},prefs)?.action;
  assert.equal(at("cdn.example.test"),undefined);
  assert.equal(at("notexample.test"),undefined);
  assert.equal(ruleHost("localhost"),undefined);
  assert.equal(ruleHost("example.test/path"),undefined);
  assert.equal(ruleHost("الملفات.example.test"),new URL("https://الملفات.example.test").hostname);
});

test("ordinary capture requests downloads and only the selected optional hosts, excluding required permissions",()=>{
  assert.deepEqual(captureAccess,{permissions:["downloads"]});
  const rules=["example.test","example.test","*.example.test","com","co.uk","fitgirl-repacks.site","online-fix.me",
    "github.com","githubusercontent.com","dodi-repacks.site","private.test","cdn.assets.test"]
    .map(host=>({host,action:"korvi"}));
  rules.push({host:"exclude.test",action:"browser"});
  const required=["https://sub.private.test/*","https://assets.test/*"];
  assert.deepEqual(siteOrigins(rules,required),["https://*.example.test/*"]);
});

test("private, game, redirected, unsafe, completed and extension downloads stay in their browser",()=>{
  for(const patch of [{incognito:true},{incognito:undefined},{danger:"dangerous"},{byExtensionId:"korvi"},
    {byExtensionName:"extension"},{method:"POST"},{state:"complete"},{error:"aborted"},{filename:"a.torrent"},
    {filename:"clip.m3u8"},{filename:"Korvi-v1.2.zip"},{mime:"application/x-bittorrent"},{mime:"text/html"},
    {finalUrl:"https://example.test/other.zip"},{referrer:"https://dodi-repacks.site/page"},
    {referrer:"https://fitgirl-repacks.site/page"},{referrer:"https://online-fix.me/page"},
    {referrer:"chrome-extension://id/index.html"},{referrer:"moz-extension://id/index.html"}]){
    assert.equal(candidate({...item,...patch},optIn),undefined,JSON.stringify(patch));
  }
  for(const url of ["https://dl.fuckingfast.co/file","https://datanodes.to/file","https://github.com/MIMOMODE/korvi/releases/file",
    "https://tunnel5.dlproxy.uk/download/example?sig=test",
    "https://uploads.online-fix.me/file","https://paste.fitgirl-repacks.site/","https://example.test/stream.mpd"]){
    assert.equal(candidate({...item,url,finalUrl:url},optIn),undefined,url);
  }
});

test("direct URLs and offered local names are sanitized without exposing credentials or executable suffixes",()=>{
  for(const url of ["https://user:password@example.test/file","https://localhost/file","https://office.local/x",
    "https://127.0.0.1/x","https://[::1]/","https://example.test:8443/x","http://example.test/","data:,text","blob:abc"]){
    assert.equal(publicSource(url),undefined,url);
  }
  for(const name of ["NUL.txt","image.exe.png","AUX.zip","lpt2.zip","file.torrent","foo/bar.mp4","foo\\test.pdf",
    "bad\u202etxt.mp3","a.exe","x".repeat(200)+".pdf"])assert.equal(validName(name),false,name);
  assert.deepEqual(manualSource("https://example.test/hello%20world.pdf#no"),{
    name:"hello world.pdf",source:"https://example.test/hello%20world.pdf",media:undefined});
  assert.equal(manualSource("https://example.test/download?id=1").name,"");
  assert.equal(manualSource("https://example.test/install.exe"),undefined);
});

test("takeover needs one recent public GET and rejects ambiguous requests",t=>{
  t.mock.timers.enable({apis:["Date"],now:1000});
  const proofs=getProofs();
  for(const patch of [{method:"POST"},{statusCode:302},{tabId:-1},{incognito:true},
    {initiator:"chrome-extension://id/"},{initiator:"https://dodi-repacks.site/"}]){
    proofs.record({...request,...patch});
    assert.equal(proofs.take(source),false);
  }
  proofs.record(request);
  assert.equal(proofs.take(source),true);
  assert.equal(proofs.take(source),false);
  proofs.record(request);
  proofs.record({...request,method:"POST"});
  assert.equal(proofs.take(source),false);
  proofs.record(request);
  t.mock.timers.tick(13000);
  assert.equal(proofs.take(source),false);
});

test("top-frame inspection ignores protected players, blob URLs and unrelated links and offers explicit HLS and DASH",()=>{
  const a=href=>({localName:"a",href,closest:()=>null});
  const video=(src,mediaKeys)=>({localName:"video",src,videoWidth:1920,videoHeight:1080,mediaKeys,closest(){return this;}});
  const base="https://media.example.test/";
  const nodes=[video(base+"protected.mp4",{}),video("blob:opaque"),video(base+"film.webm"),
    a(base+"film.webm"),a(base+"movie.mp4"),a(base+"playlist.m3u8?token=x"),a(base+"manifest.mpd"),a(base+"article"),
    {localName:"source",src:base+"withoutSuffix",type:"application/vnd.apple.mpegurl",closest:()=>video("")}];
  const inspect=Function("document","return ("+inspectTab.toString()+")()");
  const {items,protectedMedia}=inspect({querySelectorAll:()=>nodes});
  assert.equal(protectedMedia,true);
  const choices=mediaChoices(items);
  assert.deepEqual(choices.map(c=>c.media),["video","video","hls","dash","hls"]);
  assert.equal(choices[0].size,"1920×1080");
  assert.equal(choices[1].name,"movie.mp4");
});

function event(){
  const listeners=new Set();
  return {addListener:fn=>listeners.add(fn),removeListener:fn=>listeners.delete(fn),hasListener:fn=>listeners.has(fn),
    emit(...args){for(const fn of listeners)fn(...args);},size:()=>listeners.size};
}
function area(values={}){
  return {values,async get(keys){return keys===null?{...values}:
    Object.fromEntries([keys].flat().map(key=>[key,values[key]]));},
    async set(value){Object.assign(values,value);},async remove(key){delete values[key];}};
}
function fixture(settings=optIn){
  const log=[],messages=[],live={...item},windows=[],menus=[];
  const browser={
    downloads:{
      onCreated:event(),search:async()=>[{...live}],
      async pause(){log.push("pause");live.paused=true;},
      async resume(){log.push("resume");live.paused=false;},
      async cancel(){log.push("cancel");live.state="interrupted";}
    },
    runtime:{id:"extension",getURL:path=>"chrome-extension://extension/"+path},
    permissions:{contains:async()=>true,onAdded:event(),onRemoved:event()},
    storage:{local:area({capture:settings}),session:area(),onChanged:event()},
    windows:{onRemoved:event(),async create(win){windows.push(win);return {id:windows.length};}},
    contextMenus:{onClicked:event(),remove(id,callback){callback();},create(value,callback){menus.push(value);callback();}},
    webRequest:{onHeadersReceived:event()}
  };
  const send=async({type,batch,...fields})=>{
    log.push(type);
    messages.push({type,batch,...fields});
    return {batch,state:{capture:"pending",captureStatus:"started",captureCommit:"committed",captureAbort:"aborted"}[type]};
  };
  return {browser,live,log,messages,send,menus,windows};
}

test("provisional browser handoff confirms first data and durable commit before cancellation",async()=>{
  const {browser,log,send,messages}=fixture();
  assert.equal(await browserHandoff(browser,send,item,()=>optIn,async()=>{}),true);
  assert.deepEqual(log,["pause","capture","captureStatus","captureCommit","cancel"]);
  const batch=messages[0].batch;
  assert.ok(messages.every(m=>m.batch===batch));
  assert.deepEqual(messages[0],{batch,type:"capture",source,name:"archive.zip",provisional:true,size:4194304});
  assert.deepEqual(Object.keys(browser.storage.local.values),["capture"]);
});

test("when the browser could not pause or the file already finished, Manager is never contacted",async()=>{
  for(const failedPause of [true,false]){
    const {browser,log,send,live}=fixture();
    if(failedPause)browser.downloads.pause=async()=>{throw new Error("busy");};
    else live.state="complete";
    assert.equal(await browserHandoff(browser,send,item,()=>optIn),false);
    assert.deepEqual(log,[]);
  }
});

test("host refusal, duplicate, expired probe, changed rules or uncertain commit all restore the browser",async()=>{
  for(const scenario of ["duplicate","offline","timeout","aborted","revoked","unconfirmed","wrong-batch"]){
    const {browser,log,send,live}=fixture();
    let active=optIn;
    const transport=async msg=>{
      const reply=await send(msg);
      if(scenario==="duplicate" && msg.type==="capture")throw Object.assign(new Error("Duplicate"),{rejected:true});
      if(scenario==="offline" || scenario==="unconfirmed" && log.includes("captureCommit"))throw new Error("offline");
      if(scenario==="timeout" && msg.type==="captureStatus")throw new Error("deadline");
      if(scenario==="aborted" && msg.type==="capture")reply.state="aborted";
      if(scenario==="revoked" && msg.type==="captureStatus")active=captureSettings();
      if(scenario==="wrong-batch")reply.batch=crypto.randomUUID();
      return reply;
    };
    assert.equal(await browserHandoff(browser,transport,item,()=>active,async()=>{}),false,scenario);
    assert.equal(log.at(-1),"resume",scenario);
    assert.equal(!!browser.storage.local.values.captureWarning,scenario==="unconfirmed",scenario);
    assert.equal(log.includes("cancel"),false,scenario);
    assert.equal(live.paused,false);
  }
});

test("a lost acknowledgement queries the same UUID without submitting a second time",async()=>{
  const {browser,log,send}=fixture();
  let committed=false;
  const transport=async msg=>{
    const reply=await send(msg);
    if(msg.type==="captureCommit"){committed=true;throw new Error("lost");}
    return committed?{...reply,state:"committed"}:reply;
  };
  assert.equal(await browserHandoff(browser,transport,item,()=>optIn,async()=>{}),true);
  assert.deepEqual(log,["pause","capture","captureStatus","captureCommit","captureStatus","cancel"]);
  const calls=[];
  assert.equal(await manualHandoff(async msg=>{
    calls.push(msg);
    if(msg.type==="capture")throw new Error("lost");
    return {batch:msg.batch,state:"review"};
  },manualSource("https://media.example.test/movie.mpd")),"review");
  assert.equal(calls[0].provisional,false);
  assert.equal(calls[0].media,"dash");
  assert.deepEqual(calls[1],{type:"captureStatus",batch:calls[0].batch});
});

test("a worker restart reconciles only the paused item with the recorded start time",async()=>{
  for(const phase of ["pausing","pending","commit","committed","reused"]){
    const {browser,send,live,log}=fixture(),batch=crypto.randomUUID();
    live.paused=true;
    await browser.storage.local.set({[ledgerPrefix+batch]:{batch,id:item.id,startTime:item.startTime,
      phase:phase==="reused"?"pending":phase}});
    if(phase==="reused")live.startTime="2026-01-02T01:02:03.123Z";
    await recoverBrowser(browser,send);
    assert.equal(log.at(-1),phase==="reused"?"captureAbort":phase==="committed"?"cancel":"resume");
    assert.deepEqual(Object.keys(browser.storage.local.values),["capture"]);
  }
});

const tick=()=>new Promise(resolve=>setImmediate(resolve));

test("watch is absent by default and disabled when download or host permissions are missing",async()=>{
  for(const watch of [false,true]){
    const {browser,send,menus}=fixture({watch});
    browser.permissions.contains=async()=>false;
    const worker=captureWorker(browser,{capture:send});
    await worker.init();
    assert.equal(menus.length,0);
    assert.equal(browser.storage.local.values.capture.watch,false);
    assert.equal(browser.downloads.onCreated.size(),0);
    assert.equal(browser.webRequest.onHeadersReceived.size(),0);
  }
});

test("Ask leaves the browser running and consumes a proof and offer only once",async()=>{
  const {browser,log,windows,send}=fixture({watch:true,rules:authorized});
  const worker=captureWorker(browser,{capture:async msg=>{
    const reply=await send(msg);
    if(msg.type==="capture")reply.state="started";
    return reply;
  }});
  await worker.init();
  const created=browser.downloads.onCreated;
  created.emit(item); // no GET observation
  browser.webRequest.onHeadersReceived.emit(request);
  created.emit(item);
  created.emit(item);
  await tick();
  assert.equal(windows.length,1);
  assert.deepEqual(log,[]);
  const sender={id:"extension",url:windows[0].url};
  const token=new URL(sender.url).searchParams.get("capture");
  const info=await worker.handle({type:"captureInfo",token},sender);
  assert.equal(info.host,"cdn.files.example.test");
  assert.equal(info.manual,false);
  assert.ok(!JSON.stringify(info).includes("secret"));
  const accept={type:"captureAccept",token};
  await assert.rejects(worker.handle(accept,{...sender,url:"https://example.test/"}),{code:"badUrl"});
  assert.equal(await worker.handle(accept,sender),"committed");
  await assert.rejects(worker.handle(accept,sender),{code:"captureGone"});
  assert.deepEqual(log,["pause","capture","captureCommit","cancel"]);
});

test("context menu and media have separate consent and ignore private and untrusted requests",async()=>{
  const {browser,windows,menus}=fixture({menu:true,media:true});
  const sent=[];
  const worker=captureWorker(browser,{capture:async msg=>{
    sent.push(msg);
    return {batch:msg.batch,state:msg.media==="hls"?"review":"committed"};
  }});
  await worker.init();
  const click={menuItemId:menus[0].id,linkUrl:"https://example.test/report.pdf"};
  browser.contextMenus.onClicked.emit(click,{incognito:true});
  browser.contextMenus.onClicked.emit(click,{incognito:false});
  await tick();
  assert.equal(windows.length,1);
  const sender={id:"extension",url:windows[0].url};
  const token=new URL(sender.url).searchParams.get("capture");
  assert.equal(await worker.handle({type:"captureAccept",token,name:"Rapport 2026.pdf"},sender),"committed");
  assert.equal(sent[0].name,"Rapport 2026.pdf");
  assert.equal(sent[0].provisional,false);
  const popup={...sender,url:browser.runtime.getURL("index.html")};
  const media={type:"captureMedia",source:"https://media.example.test/main.m3u8"};
  await assert.rejects(worker.handle(media,{...popup,tab:{incognito:true}}),{code:"badUrl"});
  await assert.rejects(worker.handle(media,{...popup,id:"outside"}),{code:"badUrl"});
  assert.equal(await worker.handle(media,popup),"review");
  assert.equal(sent[1].media,"hls");
  await browser.storage.local.set({capture:{menu:true,media:false}});
  browser.storage.onChanged.emit({capture:{}},"local");
  await assert.rejects(worker.handle(media,popup),{code:"badUrl"});
});

test("automatic takeover cannot send a second request for duplicate onCreated events",async()=>{
  const {browser,send,log}=fixture();
  const worker=captureWorker(browser,{capture:async msg=>{
    const reply=await send(msg);
    if(msg.type==="capture")reply.state="started";
    return reply;
  }});
  await worker.init();
  for(let n=0;n<2;n++){
    browser.webRequest.onHeadersReceived.emit(request);
    browser.downloads.onCreated.emit(item);
  }
  await tick();
  assert.deepEqual(log,["pause","capture","captureCommit","cancel"]);
});

test("revoking site access during a pending handoff prevents any final commit",async()=>{
  const {browser,send,log}=fixture();
  const worker=captureWorker(browser,{capture:async msg=>{
    const reply=await send(msg);
    if(msg.type==="capture"){
      browser.permissions.onRemoved.emit({origins:["https://*.example.test/*"]});
      reply.state="started";
    }
    return reply;
  }});
  await worker.init();
  browser.webRequest.onHeadersReceived.emit(request);
  browser.downloads.onCreated.emit(item);
  await tick();
  assert.deepEqual(log,["pause","capture","captureAbort","resume"]);
});

test("manual browser resumption during commit keeps the active download and warns about duplicates",async()=>{
  const {browser,send,live,log}=fixture();
  const transport=async msg=>{
    const reply=await send(msg);
    if(msg.type==="captureCommit")live.paused=false;
    return reply;
  };
  await browserHandoff(browser,transport,item,()=>optIn,async()=>{});
  assert.equal(log.includes("cancel"),false);
  assert.equal(browser.storage.local.values.captureWarning,true);
  assert.equal(JSON.stringify(browser.storage.local.values).includes("secret"),false);
});
