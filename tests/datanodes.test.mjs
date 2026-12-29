import test from "node:test";
import assert from "node:assert/strict";
import {makeBatch,renewLink} from "../src/core/native.js";
import {outputLink} from "../src/core/jdownloader.js";
import {authorizedLocation,beginDataNodesImport,dataNodesEndpoint,dataNodesSelection,importDataNodes,inspectDataNodes,matchDownload,
  requestDataNodesImport,resolveDataNodes} from "../src/core/datanodes.js";

const name="Demo+[Edition].part001.rar";
const root="https://datanodes.to";
const page=root+"/test123/"+encodeURIComponent(name);
const endpoint=root+"/download?f=opaque-key_123=";
const signed="https://edge01.fetchio.cc/f/sample?sig=example";
const tunnel="https://tunnel5.dlproxy.uk/download/"+"A_1-".repeat(112)+"?sig="+"Y".repeat(43);
const item=()=>({name,mirrors:{datanodes:page},dnStarted:Date.now()-3000});
const record=()=>({filename:"C:\\Downloads\\"+name,referrer:endpoint,finalUrl:signed,
  state:"in_progress",danger:"safe",startTime:new Date(Date.now()-1000).toISOString()});

function replace(context,object,key,value){
  const prior=Object.getOwnPropertyDescriptor(object,key);
  Object.defineProperty(object,key,{value,configurable:true});
  context.after(()=>prior?Object.defineProperty(object,key,prior):delete object[key]);
}

test("pasted DataNodes pages are a single validated selection with no secondary source",()=>{
  const urls=[1,2,3].map(i=>root+"/file000"+i+"/Sample%20"+i+".zip");
  const items=dataNodesSelection("  "+urls.join("\r\n ")+"\n");
  assert.deepEqual(items.map(f=>f.name),["Sample 1.zip","Sample 2.zip","Sample 3.zip"]);
  assert.deepEqual(items.map(f=>f.mirrors),urls.map(datanodes=>({datanodes})));
  assert.ok(items.every(f=>f.onlyMirror==="datanodes" && f.checked && !f.direct));
  for(const bad of ["",null,"x".repeat(65537),urls[0]+" "+urls[0],urls[0]+" "+urls[0].replace("0001","0004"),
    urls[0]+" "+urls[0].replace("201.zip","204.zip"),urls[0]+" https://filekeeper.net/example/name.zip",
    urls[0]+"?next=bad",urls[0].replace("file0001","download"),urls[0].replace("to/","to.invalid/"),
    urls[0].replace("Sample","..%2fSample"),urls[0].replace(".zip",".lnk"),urls[0].replace("%20","%XX")]){
    assert.throws(()=>dataNodesSelection(bad));
  }
});

test("DataNodes port 8443 accepts only a numbered node, an archive path and the right volume",()=>{
  const file=item(),node="https://node42.datanodes.to:8443/d/"+"A".repeat(72)+"/"+encodeURIComponent(name);
  const receipt={...record(),url:node,finalUrl:node};
  assert.equal(matchDownload(file,receipt),node);
  for(const bad of [node.replace("8443","8444"),node.replace("node42","other"),node.replace(".to:",".to.example:"),
    node.replace("/d/","/other/"),node.replace("/d/A","/d/"),node.replace("https:","http:"),node.replace("node42","user@node42"),
    node+"?next=1",node+"#anchor",node.replace("001","002"),node.replace(".rar",".exe"),node.replace("Demo","%2FDemo")]){
    assert.equal(matchDownload(file,{...receipt,finalUrl:bad}),null);
  }
});

test("DataNodes signed downloads require the exact numbered server and matching browser receipt",()=>{
  const file=item();
  const download={...record(),url:tunnel,finalUrl:tunnel,referrer:root+"/",paused:true,mime:"application/x-compressed"};
  assert.equal(authorizedLocation(tunnel,file),tunnel);
  assert.equal(matchDownload(file,download),tunnel);
  const batch=makeBatch({settings:{manager:true,mirrors:false},title:"Example"},
    [{...file,page,checked:true,direct:matchDownload(file,download),provider:"datanodes"}],"direct");
  assert.deepEqual(batch.files[0].sources,[tunnel]);
  assert.equal(batch.files[0].fileKeeper,null);
  assert.equal(batch.files[0].page,null);
  assert.equal(batch.files[0].dataNodes,page);
  assert.equal(matchDownload(file,{...download,state:"complete",exists:true}),tunnel);
  for(const bad of [
    tunnel.replace("tunnel5.","."),tunnel.replace("tunnel5.","tunnel."),
    tunnel.replace(".uk/",".uk.example/"),tunnel.replace("https:","http:"),
    tunnel.replace("download/","download/../download/"),tunnel.replace("download/","other/"),
    tunnel.replace("https://","https://elsewhere@"),tunnel.replace("?sig","?other"),
    tunnel.split("?")[0],tunnel+"#part",tunnel+"&sig=abc",tunnel+"&redirect=elsewhere",
    tunnel.replace("tunnel5","cdn"),tunnel.replace(".uk/",".uk:8080/"),
    tunnel.replace("A_1-","%2f"),tunnel.replace("A_1-","../")
  ])assert.equal(authorizedLocation(bad,file),null);
  for(const extra of [{referrer:""},{referrer:"https://filekeeper.net/"},{filename:name.replace("001","002")},
       {danger:"uncommon"},{danger:"accepted"},{state:"interrupted"},{incognito:true}])
    assert.equal(matchDownload(file,{...download,...extra}),null);
});

test("ignore the unrelated page fname and bind a volume to its own DataNodes form",()=>{
  const file=item();
  const intro='<input type="hidden" name="fname" value="unrelated">';
  const field='<input name="fname" value="'+name+'">';
  const form='<form method="POST"><input name="id" value="test123">'+field+'</form>';
  const ready='<a download="'+name+'" href="'+tunnel+'">Download</a>';
  assert.deepEqual(inspectDataNodes(intro+form,file),{issue:"dnVerify"});
  assert.deepEqual(inspectDataNodes(intro+form+ready,file),{direct:tunnel});
  for(const bad of [form+form,form.replace("test123","other"),form.replace("001","002"),
    form.replace(field,""),form.replace(field,field+field),form.replace("test123","")])
    assert.deepEqual(inspectDataNodes(intro+bad+ready,file),{issue:"dnMismatch"});
});

test("reopening the verified page retains the download start, and import tolerates late filename assignment",async context=>{
  const file=item(),opened=file.dnStarted;
  beginDataNodesImport(file);
  assert.equal(file.dnStarted,opened);
  let calls=0;
  replace(context,globalThis,"chrome",{permissions:{contains:async()=>true},downloads:{search:async()=>
    ++calls===1?[]:[{...record(),url:tunnel,finalUrl:tunnel,referrer:root+"/",paused:true}]}});
  assert.equal(await importDataNodes(file,opened),tunnel);
  assert.equal(calls,2);
  const later=opened+16*60000;
  beginDataNodesImport(file,later);
  assert.equal(file.dnStarted,later);
  assert.throws(()=>beginDataNodesImport({name}),{code:"dnMismatch"});
});

test("only the exact DataNodes landing endpoint can carry the per-file key",()=>{
  assert.ok(dataNodesEndpoint(root+"/download"));
  assert.ok(dataNodesEndpoint(endpoint));
  for(const bad of [root+"/download?f=",endpoint+"&f=other",endpoint+"#next",endpoint+"&next=bad",
    endpoint.replace("https:","http:"),endpoint.replace(".to/",".to.example/"),
    endpoint.replace("datanodes","user@datanodes"),root+"/download?f="+"x".repeat(129),
    root+"/download?f=other/path"]) assert.equal(dataNodesEndpoint(bad),false);
  for(const bad of [page,endpoint,root+"/download","https://cdn.datanodes.to/download?f=key",
    "https://edge01.fetchio.cc/f/sample","https://unrelated.fetchio.cc/f/sample?sig=x",
    "https://cdn.datanodes.net/d/other.part002.rar"]) assert.equal(authorizedLocation(bad,item()),null);
});

test("strict row links and renewal never expose a different file host",async context=>{
  const file={...item(),page:"https://fuckingfast.co/sample1",provider:"filekeeper",direct:signed};
  assert.equal(outputLink(file,"dnOnly"),page);
  assert.equal(outputLink({...file,mirrors:{}},"dnOnly"),null);
  assert.equal(outputLink({...file,provider:"datanodes",direct:tunnel},"dnOnly"),tunnel);
  replace(context,globalThis,"chrome",{webRequest:{onHeadersReceived:{addListener(){},removeListener(){}}}});
  replace(context,navigator,"locks",{request:(_lock,_options,work)=>work()});
  let direct=signed;
  const requests=[];
  context.mock.method(globalThis,"fetch",async url=>{
    requests.push(url);
    const content='<a download="'+name+'" href="'+direct+'">Download</a>';
    const res=new Response(content,{headers:{"Content-Type":"text/html"}});
    return Object.defineProperty(res,"url",{value:page});
  });
  const request={name,page:null,fileKeeper:null,dataNodes:page,failedHost:"DataNodes"};
  assert.equal(await renewLink(request),null);
  direct=tunnel;
  assert.equal(await renewLink(request),tunnel);
  assert.deepEqual(requests,[page,page]);
});

test("follow one keyed page, stop at verification, then accept a host-released link on retry",async context=>{
  const origin="chrome-extension://test";
  const requested=[];
  let destination=endpoint,verified=false,receive;
  replace(context,globalThis,"location",{origin});
  replace(context,navigator,"locks",{request:(_lock,_options,work)=>work()});
  replace(context,globalThis,"chrome",{webRequest:{onHeadersReceived:{
    addListener:listener=>{receive=listener;},removeListener:()=>{receive=null;}
  }}});
  context.mock.method(globalThis,"fetch",async(url,options)=>{
    requested.push([url,options.redirect,options.method||"GET"]);
    if(url===endpoint && !verified) return new Response(null,{status:403});
    receive({initiator:origin,tabId:-1,url,method:"GET",statusCode:302,
      responseHeaders:[{name:"Location",value:url===page?destination:signed}]});
    return {type:"opaqueredirect"};
  });
  const file=item(),signal=new AbortController().signal;
  assert.deepEqual(await resolveDataNodes(file,signal),{issue:"dnVerify"});
  verified=true;
  assert.deepEqual(await resolveDataNodes(file,signal),{direct:signed});
  destination=endpoint+"&redirect=elsewhere";
  assert.deepEqual(await resolveDataNodes(file,signal),{issue:"dnVerify"});
  assert.deepEqual(requested,[page,endpoint,page,endpoint,page].map(url=>[url,"manual","GET"]));
  assert.equal(receive,null);
  assert.equal(JSON.stringify(file).includes("opaque-key"),false);
});

test("browser duplicate numbering preserves the exact volume, source, time and extension",()=>{
  const file=item(),download=record();
  const copy="C:\\Downloads\\Demo+[Edition].part001 (1).rar";
  assert.equal(matchDownload(file,{...download,filename:copy}),signed);
  assert.equal(matchDownload(file,{...download,referrer:"",url:endpoint}),signed);
  assert.equal(matchDownload(file,{...download,referrer:root+"/",url:signed,finalUrl:undefined}),signed);
  assert.equal(matchDownload(file,{...download,referrer:"",finalUrl:"https://cdn.datanodes.net/d/test123"}),
    "https://cdn.datanodes.net/d/test123");
  for(const bad of [{filename:copy.replace("001","002")},{filename:copy.replace(" (1)"," (unknown)")},
    {filename:copy+".exe"},{filename:"Demo+[Edition].part001.rar (1)"},{finalUrl:endpoint,url:signed},
    {finalUrl:"https://cdn.datanodes.to/captcha"},{finalUrl:"https://edge01.fetchio.cc/f/unsigned"},
    {referrer:"https://filekeeper.net/download"},{referrer:endpoint+"&other=volume"},
    {startTime:"invalid"},{startTime:new Date(file.dnStarted-1).toISOString()},
    {startTime:new Date(Date.now()+60000).toISOString()},{state:"interrupted"},{danger:"accepted"},
    {mime:"text/html"},{error:"NETWORK_FAILED"},{byExtensionId:"other"},{incognito:true}]){
    assert.equal(matchDownload(file,{...download,...bad}),null);
  }
});

test("an explicit import requests permission, searches only matching names and refuses a stale popup",async context=>{
  const file=item(),download=record(),calls=[];
  let allowed=false;
  replace(context,globalThis,"chrome",{
    permissions:{request:async()=>allowed,contains:async()=>allowed},
    downloads:{search:async query=>{
      calls.push(query);
      return [{...download,filename:name.replace("001","002")},
        {...download,filename:"C:\\Downloads\\Demo+[Edition].part001 (12).rar"}];
    }}
  });
  await assert.rejects(requestDataNodesImport(file),{code:"denied"});
  await assert.rejects(importDataNodes(file,file.dnStarted),{code:"denied"});
  allowed=true;
  const started=await requestDataNodesImport(file);
  assert.equal(started,file.dnStarted);
  await assert.rejects(importDataNodes(file,started-1),{code:"dnVerify"});
  assert.equal(calls.length,0);
  assert.equal(await importDataNodes(file,started),signed);
  const pattern=new RegExp(calls[0].filenameRegex);
  assert.ok(pattern.test(download.filename));
  assert.ok(pattern.test("C:\\Downloads\\Demo+[Edition].part001 (12).rar"));
  assert.ok(!pattern.test(download.filename.replace("001","002")));
  assert.ok(!pattern.test(download.filename+".exe"));
  assert.equal(Date.parse(calls[0].startedAfter),started-1);
  file.dnStarted=Date.now()-16*60*1000;
  await assert.rejects(importDataNodes(file,file.dnStarted),{code:"dnVerify"});
  assert.equal(calls.length,1);
});
