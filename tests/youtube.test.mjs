import test from "node:test";
import assert from "node:assert/strict";
import {inspectYouTube,watchingYouTube,youtubeFile,youtubeId} from "../src/core/youtube.js";
import {captureWorker} from "../src/core/capture-worker.js";
import {createNative} from "../src/core/native.js";

const id="xYz1_2-3abC",source="https://www.youtube.com/watch?v="+id;
const url=source+"&list=not-a-playlist-to-forward&si=secret&t=30s#extra";
const sender={id:"extension",url:"chrome-extension://extension/index.html"};
const action={type:"captureYouTube",format:"mp4",id,tabId:5};

test("only an unambiguous watch or Shorts video ID can leave the browser",()=>{
  for(const watch of [url,source.replace("www.","m."),"https://youtube.com/shorts/"+id+"?feature=share"])
    assert.equal(youtubeId(watch),id);
  for(const watch of [source+"q",source+"&v="+id,source.replace("https:","http:"),source.replace(".com",".com.evil.example"),
    source.replace("www.","music."),source.replace("www.","user@"),source.replace("www.","www.evil."),
    "https://www.youtube.com/playlist?list="+id,"https://youtube.com/shorts/"+id+"?v=abcdefghijk",
    "https://www.youtube.com/embed/"+id,"https://www.youtube.com/live/"+id,"blob:"+source,""])
    assert.equal(youtubeId(watch),undefined,watch);
});

test("YouTube export produces a safe local filename and only two allowed media formats",()=>{
  for(const title of ["con","lpt1","NUL.txt","lpt²","x.exe","y.COM.txt","...",".","   "])
    assert.equal(youtubeFile({id,title},"mp3").name,"YouTube "+id+".mp3");
  const clip=youtubeFile({id,title:"  1/2 : اختبار | Été ? *   "},"mp4");
  assert.deepEqual(clip,{source,name:"1 2 اختبار Été.mp4",media:"youtube-mp4"});
  assert.ok(youtubeFile({id,title:"x"+"📽".repeat(123)},"mp4").name.isWellFormed());
  assert.throws(()=>youtubeFile({id,title:"clip"},"webm"),{code:"badUrl"});
});

test("isolated player inspection skips ads, stale players, gated media, hidden players and live streams",()=>{
  const inspect=Function("location","document","expected","id","return ("+inspectYouTube.toString()+")(expected,id)");
  const scan=({classes=[],playing=id,expected=url,href=source,...props}={})=>{
    const video={duration:65.6,closest:()=>null,...props};
    const player={matches:selector=>classes.some(name=>selector.split(", ").includes("."+name)),
      closest:()=>null,querySelector:q=>q.startsWith("video")?video:{href}};
    const root={getAttribute:()=>playing,querySelector:q=>q.includes("player")?player:null};
    const document={title:"(2) Test video - YouTube",querySelector:()=>root};
    return inspect(new URL(url),document,expected,id);
  };
  assert.deepEqual(scan(),{title:"Test video",duration:66});
  for(const patch of [{playing:"abcdefghijk"},{expected:source},{href:source.replace(id,"abcdefghijk")},
    {classes:["ad-showing"]},{classes:["ad-interrupting"]},{closest:()=>({})},{checkVisibility:()=>false},{duration:NaN},{duration:0},{error:{}}])
    assert.equal(scan(patch),undefined);
  assert.equal(scan({mediaKeys:{}}).issue,"captureProtected");
  assert.equal(scan({duration:Infinity}).issue,"youtubeLive");
  assert.equal(scan({classes:["ytp-live"]}).issue,"youtubeLive");
  assert.equal(scan({classes:["ytp-error"]}).issue,"youtubeUnavailable");
});

function fixture(){
  const tab={id:5,incognito:false,url},calls=[];
  const data={title:" A\r\n local\u202E / test ",duration:65};
  const api={runtime:{id:sender.id,getURL:()=>sender.url},
    tabs:{query:async options=>{assert.deepEqual(options,{active:true,lastFocusedWindow:true});return [tab];}},
    scripting:{executeScript:async options=>{
      calls.push(options);
      return [{result:data}];
    }},
    storage:{local:{get:async()=>({})}}
  };
  return {tab,calls,data,api};
}

test("passive discovery inspects only the selected YouTube tab and sends no request to Manager",async()=>{
  const {tab,calls,api}=fixture();
  for(const patch of [{url:"https://www.example.test/"},{incognito:true},{pendingUrl:"https://example.com/"}]){
    const original={...tab};
    Object.assign(tab,patch);
    assert.equal(await watchingYouTube(api),undefined);
    Object.assign(tab,original,{pendingUrl:undefined});
  }
  assert.deepEqual(calls,[]);
  assert.deepEqual(await watchingYouTube(api),{id,tabId:5,title:"A local / test",duration:65});
  assert.deepEqual(calls,[{target:{tabId:5},func:inspectYouTube,args:[url,id]}]);
});

test("an explicit action uses the current player, never a supplied source, name or batch",async()=>{
  const {api}=fixture();
  const requests=[];
  const worker=captureWorker(api,{supportsYouTube:async()=>true,capture:async p=>{
    requests.push(p);return {batch:p.batch,state:p.media==="youtube-mp4"?"committed":"review"};
  }});
  await worker.init();
  for(const format of ["mp4","mp3"]){
    assert.equal(await worker.handle({...action,format,source:"https://example.org/",name:"fake.exe",batch:"forged"},sender),
      format==="mp4"?"committed":"review");
    const record=requests.at(-1);
    assert.match(record.batch,/^[a-f0-9-]{36}$/);
    assert.deepEqual(record,{type:"captureYouTube",batch:record.batch,source,name:"A local test."+format,
      media:"youtube-"+format,provisional:false});
  }
  assert.notEqual(requests[0].batch,requests[1].batch);
});

test("the action is rejected when the tab changes while Manager starts, or the player is blocked",async()=>{
  const {api,tab,data}=fixture();
  let navigate=true,sent=0;
  const worker=captureWorker(api,{supportsYouTube:async()=>{
    if(navigate)tab.url=source.replace(id,"abcdefghijk");
    return true;
  },capture:async()=>{sent++;}});
  await worker.init();
  await assert.rejects(worker.handle(action,sender),{code:"youtubeChanged"});
  navigate=false;
  tab.url=source;
  tab.incognito=true;
  await assert.rejects(worker.handle(action,sender),{code:"youtubeChanged"});
  tab.incognito=false;
  data.issue="captureProtected";
  delete data.duration;
  await assert.rejects(worker.handle(action,sender),{code:"captureProtected"});
  assert.equal(sent,0);
});

test("a page script, an unsupported format or a disabled YouTube setting cannot even launch Manager",async()=>{
  const {api}=fixture();
  let count=0;
  const worker=captureWorker(api,{supportsYouTube:async()=>{count++;return false;}});
  await worker.init();
  for(const origin of [{...sender,url:source},{...sender,id:"other"},{...sender,tab:{incognito:true}}])
    await assert.rejects(worker.handle(action,origin),{code:"badUrl"});
  await assert.rejects(worker.handle({...action,format:"exe"},sender),{code:"badUrl"});
  api.storage.local.get=async()=>({capture:{youtube:false}});
  await worker.init();
  await assert.rejects(worker.handle(action,sender),{code:"badUrl"});
  assert.equal(count,0);
});

test("legacy native hosts never receive a watch page and a lost reply uses only a read-only check",async t=>{
  const {api}=fixture();
  const old=globalThis.chrome;
  t.after(()=>{globalThis.chrome=old;});
  const event=()=>({addListener(fn){this.fn=fn;},removeListener(){this.fn=null;}});
  const calls=[];
  let ready=false,duplicate=false;
  globalThis.chrome={
    runtime:{connectNative(){return {
      onMessage:event(),onDisconnect:event(),disconnect(){},
      postMessage(request){
        calls.push(request);
        queueMicrotask(()=>{
          if(request.type==="captureYouTube"){
            if(duplicate)return this.onMessage.fn({ok:false,error:"Rejected",reason:"Duplicate"});
            return this.onDisconnect.fn();
          }
          const result=request.type==="captureStatus"?{batch:request.batch,state:"committed"}:
            {youTube:ready || undefined,progress:[],renew:[],pending:false,batches:[]};
          this.onMessage.fn({ok:true,result});
        });
      }
    };}},
    storage:{session:{set:async()=>{}},local:{set:async()=>{},remove:async()=>{}}}
  };
  const worker=captureWorker(api,createNative());
  await worker.init();
  await assert.rejects(worker.handle(action,sender),{code:"youtubeUpdate"});
  assert.deepEqual(calls,[{type:"status"}]);
  ready=true;
  assert.equal(await worker.handle(action,sender),"committed");
  const capture=calls.filter(q=>q.type!=="poll");
  assert.deepEqual(capture.map(q=>q.type),["status","status","captureYouTube","captureStatus"]);
  assert.equal(capture[2].batch,capture[3].batch);
  duplicate=true;
  await assert.rejects(worker.handle(action,sender),{code:"youtubeDuplicate"});
  assert.equal(calls.filter(q=>q.type==="captureStatus").length,1);
});
