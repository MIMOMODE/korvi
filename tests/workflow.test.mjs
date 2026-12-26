import test from "node:test";
import assert from "node:assert/strict";
import {readFile} from "node:fs/promises";
import {applyPreferences,automaticReady,chosen,interrupt,preferences,record,rememberJob} from "../src/core/preferences.js";
import {sourceURL,parseGame} from "../src/core/links.js";
import {newJob,run} from "../src/core/runner.js";
import {fileKeeperEndpoint,readFileKeeperPage,resolveFileKeeper} from "../src/core/filekeeper.js";
import {inspectDataNodes} from "../src/core/datanodes.js";
import {t} from "../src/core/i18n.js";

const game=sourceURL("https://fitgirl-repacks.site/demo/");
const part=n=>"Demo.part00"+n+".rar";
const direct=n=>"https://dl.fuckingfast.co/dl/mock-"+n;
const noop=()=>{};
function jobFor(names,profile={}) {
  const job=newJob(game,preferences(profile));
  job.items=names.map((name,i)=>({name,direct:direct(i),state:"ready"}));
  job.noLanguage=applyPreferences(job.items,job.settings);
  return job;
}

test("invalid preferences cannot opt in to automatic transfer or drop files",()=>{
  const profile=preferences({packs:["no-such-pack"],extras:0,language:"xx",theme:"bad",auto:"yes"});
  assert.deepEqual(profile,{language:"en",packs:[],extras:true,auto:false,autoTorrents:true,theme:"system",mirrors:true,history:true,notifyExtract:true,notifyStart:true,remote:false,manager:false});
  const job=jobFor([part(1),"fg-optional-soundtrack.bin","fg-selective-arabic.bin"],profile);
  assert.equal(chosen(job).length,3);
  assert.equal(automaticReady(job),false);
});

test("language groups, extras, titles and unrecognized packs stay distinct",()=>{
  const names=["Bonus_Audio_--_fitgirl-repacks.site_--_.part01.rar",part(1),
    "fg-selective-arabic-english.bin","fg-selective-french.part1.rar","fg-optional-4k.part2.rar",
    "fg-selective-unknown.bin","fg-selective-italian.bin","fg-selective-français.part2.rar"];
  const job=jobFor(names,{packs:["ar","fr"],extras:false});
  assert.deepEqual(chosen(job).map(i=>i.name),[names[0],names[1],names[2],names[3],names[5],names[7]]);
  assert.equal(job.noLanguage,false);
  const other=jobFor(["fg-optional-english.bin","fg-optional-french.bin"],{packs:["en"]});
  assert.deepEqual(chosen(other).map(i=>i.name),["fg-optional-english.bin"]);
});

test("automatic start requires a complete, unedited selection with no warnings",()=>{
  const config={auto:true,packs:["fr"],extras:false};
  const job=jobFor([part(1),part(2),"fg-selective-french.bin","fg-optional-extra.bin"],config);
  assert.equal(automaticReady(job),true);
  for(const change of [{submitted:true},{problem:{}},{restored:true},{warnings:[{}]},{listFailure:true}]){
    assert.equal(automaticReady({...job,...change}),false);
  }
  job.items[0].checked=false;
  assert.equal(automaticReady(job),false);
  job.items[0].checked=true;
  job.items[1].direct=job.items[0].direct;
  assert.equal(automaticReady(job),false);
  assert.equal(automaticReady(jobFor([part(1),part(3)],config)),false);
  assert.equal(automaticReady(jobFor([part(1),"fg-selective-english.bin"],config)),false);
  assert.equal(automaticReady(jobFor([part(1),"fg-selective-english.bin"],{auto:true,packs:["en","fr"]})),false);
});

test("history stores choices without paste keys, mirror keys or resolved links",()=>{
  const job=jobFor([part(1),part(2)]);
  job.url="https://paste.fitgirl-repacks.site/?1234567890abcdef#"+"A".repeat(40);
  job.mirrors={filekeeper:"secret"};
  job.items[0].checked=false;
  const entry=record(job);
  assert.deepEqual(entry.overrides,{[part(1)]:false});
  assert.equal(entry.url,job.url.split("#")[0]);
  assert.doesNotMatch(JSON.stringify(entry),/mock-|AAAA|secret|dl\.fuckingfast/);
  const restored=newJob(sourceURL(job.url),job.settings,entry);
  assert.deepEqual(record(restored).overrides,entry.overrides);
  const next=[{name:part(2)},{name:part(1)}];
  applyPreferences(next,job.settings,entry.overrides);
  assert.deepEqual(next.map(i=>i.checked),[true,false]);
});

test("history retains 20 distinct sources, newest first",()=>{
  let history=[];
  for(let i=0;i<22;i++){
    const job=newJob(new URL("https://fitgirl-repacks.site/game"+i+"/"),preferences());
    history=rememberJob(history,job);
  }
  assert.equal(history.length,20);
  assert.match(history[0].url,/game21/);
  assert.match(history[19].url,/game2/);
  const updated=newJob(new URL(history[12].url),preferences());
  history=rememberJob(history,updated);
  assert.equal(history.length,20);
  assert.equal(history[0].id,updated.id);
  assert.equal(history.filter(entry=>entry.url===updated.url).length,1);
});

test("wake after interruption keeps completed work and never retries a pending POST",()=>{
  const job=jobFor([part(1),part(2)],{auto:true});
  job.phase="resolving";
  job.items[1]={state:"loading",checked:true,name:part(2)};
  interrupt(job);
  assert.equal(job.phase,"paused");
  assert.equal(job.items[0].direct,direct(0));
  assert.equal(job.items[1].state,"waiting");
  job.phase="sending";
  job.submitted=true;
  interrupt(job);
  assert.equal(job.phase,"jdUnknown");
  assert.equal(automaticReady(job),false);
});

test("worker parser ignores comments and scripts, checks mirror identity and verification",()=>{
  const parsed=parseGame('<article><h1 class="entry-title">A &amp; B</h1><div class="entry-content">'+
    '<script>throw new Error("should never run")</script><aside>https://fuckingfast.co/spam</aside>'+
    '<a href="https://fuckingfast.co/demo1#Demo.part001.rar">file</a></div></article>');
  assert.equal(parsed.title,"A & B");
  assert.equal(parsed.items.length,1);
  const name=part(1);
  const item={name,mirrors:{datanodes:"https://datanodes.to/code/"+name}};
  const link="https://cdn.datanodes.to/d/test1";
  const html='<input name="id" value="code"><a href="'+link+'" download="'+name+'">link</a>';
  assert.equal(inspectDataNodes(html,item).direct,link);
  assert.equal(inspectDataNodes('<div class="cf-turnstile"></div>'+html,item).issue,"dnVerify");
  assert.equal(inspectDataNodes(html.replace('value="code"','value="other"'),item).issue,"dnMismatch");
  const form='<h1>'+name+'</h1><div id="download-countdown" data-code="code" data-countdown="2" data-has-captcha="false" data-has-password="false"></div>';
  const page="https://filekeeper.net/code/"+name;
  assert.equal(readFileKeeperPage(form,item,page).seconds,2);
  assert.equal(readFileKeeperPage(form,item,page).body.has("dl_token"),false);
  assert.throws(()=>readFileKeeperPage(form.replace("false","true"),item,page),{code:"fkManual"});
});

test("FileKeeper only posts back to the fixed endpoint or its opaque file key",()=>{
  const root="https://filekeeper.net/download";
  for(const suffix of ["","?f=abc_DEF-123","?f=opaqueKey=="]) assert.ok(fileKeeperEndpoint(root+suffix));
  for(const suffix of ["?f=","?f=a&f=b","?f=a&next=evil","?next=foo","?f=a#frag","?f=a/b","?f="+"a".repeat(129)])
    assert.equal(fileKeeperEndpoint(root+suffix),false);
  for(const origin of ["http://filekeeper.net","https://filekeeper.net.example.org","https://user@filekeeper.net"])
    assert.equal(fileKeeperEndpoint(origin+"/download?f=valid"),false);
});

test("the FileKeeper free form returns its token only to the exact file page",async context=>{
  const item={name:part(1),mirrors:{filekeeper:"https://filekeeper.net/code/"+part(1)}};
  const action="https://filekeeper.net/download?f=opaque_123";
  const html='<h1>'+item.name+'</h1><div id="download-countdown" data-code="code" data-countdown="1" data-dl-token="key+abc=" data-has-captcha="false" data-has-password="false"></div>';
  const signed="https://edge01.fetchio.cc/f/example?sig=test";
  const origin="chrome-extension://extension";
  const restore=[];
  function temporary(obj,key,value){
    const old=Object.getOwnPropertyDescriptor(obj,key);
    Object.defineProperty(obj,key,{configurable:true,value});
    restore.push(()=>old?Object.defineProperty(obj,key,old):delete obj[key]);
  }
  context.after(()=>restore.reverse().forEach(fn=>fn()));
  let receive,posts=0;
  temporary(navigator,"locks",{request:(_name,_options,work)=>work()});
  temporary(globalThis,"location",{origin});
  temporary(globalThis,"chrome",{webRequest:{onHeadersReceived:{
    addListener:listener=>{receive=listener;},removeListener:()=>{receive=null;}
  }}});
  context.mock.method(globalThis,"fetch",async(url,options)=>{
    if(url===item.mirrors.filekeeper){
      const response=new Response(html,{headers:{"Content-Type":"text/html"}});
      Object.defineProperty(response,"url",{value:action});
      return response;
    }
    assert.equal(url,action);
    assert.equal(options.method,"POST");
    assert.equal(options.redirect,"manual");
    assert.equal(options.body.get("dl_token"),"key+abc=");
    posts++;
    receive({initiator:origin,tabId:-1,url,method:"POST",statusCode:302,responseHeaders:[{name:"Location",value:signed}]});
    return {type:"opaqueredirect"};
  });
  assert.equal(await resolveFileKeeper(item,new AbortController().signal),signed);
  assert.equal(posts,1);
  assert.equal(receive,null);
  assert.equal(JSON.stringify(item).includes("key+abc"),false);
});

test("resume resolves only outstanding checked files and saves before posting once",async context=>{
  const posts=[], reads=[], checkpoints=[];
  const job=jobFor([part(1),part(2),"fg-optional-extra.bin"],{auto:true,extras:false});
  job.items[1].direct=job.items[2].direct=null;
  job.items[1].page="https://fuckingfast.co/vol2";
  context.mock.method(globalThis,"fetch",async(input,opts)=>{
    const url=String(input);
    if(url==="http://127.0.0.1:9666/flash/") return new Response("JDownloader");
    if(url.endsWith("/flash/add")) {
      posts.push(Object.fromEntries(opts.body.entries()));
      return new Response("ok");
    }
    reads.push(url);
    return new Response(direct(2));
  });
  const save=async()=>{checkpoints.push([job.phase,job.submitted,posts.length]);};
  await run(job,{type:"retry"},new AbortController(),save,noop);
  assert.deepEqual(reads,["https://fuckingfast.co/vol2"]);
  assert.deepEqual(posts,[{autostart:"true",urls:"directhttp://"+direct(0)+"\r\ndirecthttp://"+direct(2)}]);
  assert.deepEqual(checkpoints.at(-1),["sending",true,0]);
  assert.equal(job.phase,"sent");
  await run(job,{type:"retry"},new AbortController(),save,noop);
  assert.equal(posts.length,1);
});

test("explicitly requested single files override optional pack exclusions",async context=>{
  const url=sourceURL("https://fuckingfast.co/single#fg-optional-demo.bin");
  const job=newJob(url,preferences({extras:false}));
  context.mock.method(globalThis,"fetch",async()=>new Response(direct(1)));
  await run(job,{type:"start"},new AbortController(),noop,noop);
  assert.equal(job.phase,"complete");
  assert.equal(job.items[0].checked,true);
});

test("popup markup references valid messages and has unique element IDs",async()=>{
  const html=await readFile(new URL("../index.html",import.meta.url),"utf8");
  const ids=[...html.matchAll(/\sid="([^"]+)"/g)].map(m=>m[1]);
  assert.equal(ids.length,new Set(ids).size);
  for(const [,key] of html.matchAll(/data-(?:i18n|title|aria-label|placeholder)="([^"]+)"/g)){
    assert.ok(t(key));
  }
  const manifest=JSON.parse(await readFile(new URL("../manifest.json",import.meta.url),"utf8"));
  assert.equal(manifest.action.default_popup,"index.html");
  assert.equal(manifest.background.type,"module");
  assert.ok(!manifest.host_permissions.includes("<all_urls>"));
});
