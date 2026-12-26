import test from "node:test";
import assert from "node:assert/strict";
import {captureSettings,releasableOrigins} from "../src/core/capture.js";
import {pageFile,pageMediaWorker} from "../src/core/page-media.js";
import {textFor} from "../src/core/i18n.js";

const url="https://player.example.test/film";
const sender={id:"ext",url,origin:new URL(url).origin,documentId:"doc1",frameId:0,
  tab:{id:55,active:true,incognito:false,url}};
const clip={type:"pageMedia",kind:"file",source:"https://cdn.example.test/show.webm?v=8#t=20",format:"mp4",title:"A / test"};
const id="KrvQA0000_2",video="https://www.youtube.com/watch?v="+id;

function fixture(capture={onPage:true}){
  const state={capture,settings:{language:"en"}},scripts=[],calls=[],messages=[],frames=[],actions=[];
  const grants=new Set(["https://*/*"]);
  const event=()=>({addListener(fn){this.fire=fn;}});
  const api={
    runtime:{id:"ext",getManifest:()=>({}),onInstalled:event()},
    storage:{local:{get:async()=>structuredClone(state),set:async patch=>Object.assign(state,patch)},onChanged:event()},
    permissions:{contains:async ({origins:[pattern]})=>grants.has("https://*/*") || grants.has(pattern),onRemoved:event(),onAdded:event()},
    scripting:{
      getRegisteredContentScripts:async()=>scripts,
      registerContentScripts:async items=>{scripts.push(...items);},
      unregisterContentScripts:async()=>{scripts.length=0;},
      updateContentScripts:async items=>{scripts.splice(0,scripts.length,...items);},
      executeScript:async options=>{
        if(options.func)return options.args?[{frameId:0,result:true},{frameId:7,result:false}]:[{result:api.frame}];
        frames.push(options);
        return [];
      }
    },
    tabs:{get:async()=>api.tab,query:async()=>[api.tab,{...api.tab,id:56,incognito:true},{...api.tab,id:57,discarded:true}],
      sendMessage:async (id,msg,target)=>{
        messages.push({id,msg,target});
        return msg.type==="pageMediaValidate"?api.proof():false;
      }}
  };
  api.tab={...sender.tab};
  api.proof=()=>true;
  const native={supportsMediaFile:async()=>{calls.push("file");return true;},
    supportsYouTube:async()=>{calls.push("youtube");return true;},
    capture:async payload=>{actions.push(payload);return {batch:payload.batch,state:api.review?"review":"committed"};}};
  const worker=pageMediaWorker(api,native);
  const sync=async()=>{
    api.storage.onChanged.fire({capture:{newValue:state.capture}},"local");
    return worker.handle({type:"pageMediaInit"},sender);
  };
  return {state,scripts,calls,actions,messages,frames,grants,api,native,worker,sync};
}

test("page controls are opt-in and keep ordinary download and mandatory game grants separate",()=>{
  assert.equal(captureSettings({onPage:"yes"}).onPage,false);
  const settings=captureSettings({watch:true,rules:[{host:"other.example.test",action:"ask"}],
    pageSites:["cdn.example.test","cdn.example.test","localhost","127.0.0.1","../test","x.test:80"]});
  assert.deepEqual(settings.pageSites,["cdn.example.test"]);
  const required=["https://fitgirl-repacks.site/*","https://api.github.com/*"];
  const drop=["https://*/*","https://*.example.test/*","https://cdn.example.test/*","https://*.github.com/*",
    "https://other.example.test/*","https://www.remove.test/*"];
  assert.deepEqual(releasableOrigins(drop,required,settings),["https://www.remove.test/*"]);
  assert.deepEqual(releasableOrigins(drop,required,{...settings,onPage:true}),[]);
});

test("on-page registration is durable, limited to eligible frames and immediately removed when disabled",async()=>{
  const f=fixture({});
  await f.worker.init();
  assert.deepEqual(f.scripts,[]);
  assert.equal((await f.worker.handle(clip,sender)).ok,false);
  f.state.capture={onPage:true};
  assert.deepEqual(await f.sync(),{ok:true,data:{language:"en",youtube:true}});
  assert.deepEqual(f.scripts,[{id:"korvi-page-media",allFrames:true,runAt:"document_idle",persistAcrossSessions:true,
    matches:["https://*/*"],js:["src/on-page.js"]}]);
  assert.deepEqual(f.frames,[{target:{tabId:55,allFrames:true},files:["src/on-page.js"]}]);
  await f.sync();
  assert.equal(f.frames.length,1);
  f.state.capture={pageSites:["player.example.test"]};
  await f.sync();
  assert.deepEqual(f.scripts[0].matches,["https://player.example.test/*"]);
  assert.deepEqual(f.frames.at(-1).target,{tabId:55,frameIds:[0]});
  assert.equal((await f.worker.handle(clip,{...sender,url:"https://other.example.test/",origin:"https://other.example.test"})).ok,false);
  f.state.capture={};
  await f.sync();
  assert.deepEqual(f.scripts,[]);
  assert.equal(f.messages.at(-1).msg.type,"pageMediaDisable");
  assert.equal((await f.worker.handle(clip,sender)).ok,false);
  assert.deepEqual(f.actions,[]);
});

test("permission revocation in the browser disables restored controls",async()=>{
  const f=fixture();
  await f.worker.init();
  f.grants.clear();
  f.api.permissions.onRemoved.fire();
  assert.equal((await f.worker.handle(clip,sender)).ok,false);
  assert.equal(f.state.capture.onPage,false);
  assert.deepEqual(f.scripts,[]);
});

test("page requests require a trusted click on a visible player in the matching normal HTTPS frame",async()=>{
  const f=fixture();
  await f.worker.init();
  for(const patch of [{frameId:-1},{tab:null},{tab:{...sender.tab,incognito:true}},{id:"other"},
    {url:"http://player.example.test/"},{origin:"null"},{url:"chrome-extension://ext/index.html"}]){
    assert.equal((await f.worker.handle(clip,{...sender,...patch})).ok,false);
  }
  f.api.tab.active=false;
  assert.equal((await f.worker.handle(clip,sender)).ok,false);
  f.api.tab.active=true;
  f.api.proof=()=>false;
  assert.equal((await f.worker.handle(clip,sender)).ok,false);
  assert.deepEqual(f.calls,[]);
  assert.deepEqual(f.actions,[]);
});

test("a slow native startup, revoked player, old Manager and duplicate click never commit an unsafe transfer",async()=>{
  const f=fixture();
  await f.worker.init();
  f.native.supportsMediaFile=async()=>false;
  assert.deepEqual(await f.worker.handle(clip,sender),{ok:false,detail:textFor("en","pageUpdate")});
  const gate=Promise.withResolvers();
  f.native.supportsMediaFile=()=>gate.promise;
  const first=f.worker.handle(clip,sender);
  await new Promise(r=>setImmediate(r));
  assert.deepEqual(await f.worker.handle(clip,sender),{ok:false,detail:textFor("en","youtubePending")});
  f.api.proof=()=>false;
  gate.resolve(true);
  assert.deepEqual(await first,{ok:false,detail:textFor("en","pageChanged")});
  assert.deepEqual(f.actions,[]);
});

test("all six video/audio and playlist conversions send a canonical URL and a generated batch after exact approval",async()=>{
  const f=fixture();
  await f.worker.init();
  for(const [kind,ext] of [["file","webm"],["hls","m3u8"],["dash","mpd"]]){
    for(const format of ["mp4","mp3"]){
      const source=clip.source.replace("webm",ext);
      f.api.review=format==="mp3";
      const result=await f.worker.handle({...clip,source,format,kind},sender);
      assert.deepEqual(result,{ok:true,data:f.api.review?"review":"committed"});
      const payload=f.actions.at(-1);
      assert.match(payload.batch,/^[a-f0-9-]{36}$/);
      assert.deepEqual(payload,{batch:payload.batch,type:"captureMediaFile",source:source.split("#")[0],
        media:kind+"-"+format,provisional:false,name:"A test."+format});
      assert.deepEqual(f.messages.at(-1).target,{frameId:0,documentId:"doc1"});
    }
  }
  assert.equal(f.actions.length,6);
  assert.equal(f.messages.filter(m=>m.msg.type==="pageMediaValidate").length,12);
});

test("raw Google video hosts, cross-site YouTube identity, mismatched kind, protected URLs and forged types are refused",()=>{
  const frame=new URL(url);
  for(const source of ["blob:local","data:foo","https://127.0.0.1/player.mp4","https://user:secret@host.test/track",
    "https://foo.test/movie.m3u8","https://x.googlevideo.com/media","https://youtube.com/media",
    "https://www.youtube-nocookie.com/media","https://host.test/download.exe"]){
    assert.throws(()=>pageFile({...clip,source},frame));
  }
  assert.throws(()=>pageFile({...clip,kind:"youtube",source:video},frame));
  assert.throws(()=>pageFile({...clip,kind:"youtube",source:video},new URL(video.replace(id,"KrvQA0000_3"))));
  assert.throws(()=>pageFile({...clip,format:"bat"},frame));
  assert.throws(()=>pageFile({...clip,kind:"other"},frame));
  assert.throws(()=>pageFile(clip,new URL(video)));
});

test("YouTube SPA and privacy-enhanced embeds require the current frame's ID, even after a history change",async()=>{
  const f=fixture();
  await f.worker.init();
  const action={...clip,kind:"youtube",source:video};
  const old=video.replace(id,"KrvQA0000_1");
  const youtube={...sender,url:old,origin:new URL(old).origin};
  f.api.tab.url=video+"&list=discard";
  assert.equal((await f.worker.handle(action,youtube)).ok,true);
  assert.equal(f.actions[0].type,"captureYouTube");
  assert.equal(f.actions[0].source,video);
  f.api.frame="https://www.youtube-nocookie.com/embed/"+id;
  const embedded={...sender,frameId:2,url:f.api.frame,origin:new URL(f.api.frame).origin};
  assert.equal((await f.worker.handle(action,embedded)).ok,true);
  assert.equal(f.messages.at(-1).target.frameId,2);
  f.state.capture.youtube=false;
  assert.equal((await f.sync()).data.youtube,false);
  assert.equal((await f.worker.handle(action,embedded)).ok,false);
  assert.deepEqual(f.calls,["youtube","youtube"]);
});
