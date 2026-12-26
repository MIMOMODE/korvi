// Simulate browser events only. A separate DEBUG Manager process consumes
// real little-endian native messages, runs the queue and writes a test file.
import {spawn} from "node:child_process";
import {once} from "node:events";
import {readFile,readdir} from "node:fs/promises";
import {join} from "node:path";
import assert from "node:assert/strict";
import {setTimeout as sleep} from "node:timers/promises";
import {browserHandoff} from "../../src/core/handoff.js";
import {createNative} from "../../src/core/native.js";
import {captureSettings} from "../../src/core/capture.js";

const [exe,dir]=process.argv.slice(2);
const child=spawn(exe,["--test-capture",dir],{windowsHide:true,stdio:["pipe","pipe","inherit"]});
const exited=once(child,"exit");
const log=[],saved={},session={};
const storage=target=>({
  set:async values=>Object.assign(target,values),
  remove:async key=>delete target[key],
  get:async()=>target
});
const listeners=new Set();
let buffer=Buffer.alloc(0);
child.stdout.on("data",data=>{
  buffer=Buffer.concat([buffer,data]);
  while(buffer.length>=4 && buffer.length>=4+buffer.readUInt32LE()){
    const size=buffer.readUInt32LE();
    const reply=JSON.parse(buffer.subarray(4,4+size));
    buffer=buffer.subarray(4+size);
    for(const receive of [...listeners])receive(reply);
  }
});
globalThis.chrome={
  runtime:{connectNative(name){
    assert.equal(name,"com.mimomode.korvi");
    return {
      disconnect(){},onDisconnect:{addListener(){}},
      onMessage:{addListener:f=>listeners.add(f),removeListener:f=>listeners.delete(f)},
      postMessage(value){
        const bytes=Buffer.from(JSON.stringify(value)),header=Buffer.alloc(4);
        header.writeUInt32LE(bytes.length);
        child.stdin.write(Buffer.concat([header,bytes]));
      }
    };
  }},
  storage:{local:storage(saved),session:storage(session)}
};
const options=()=>captureSettings({watch:true,action:"ask",rules:[{host:"files.test",action:"korvi"}]});
const native=createNative();
async function run(id,name,size){
  const item={id,filename:name,url:"https://files.test/"+name,state:"in_progress",startTime:new Date().toISOString(),
    paused:false,totalBytes:size,incognito:false,danger:"safe"};
  chrome.downloads={
    search:async()=>[{...item}],
    pause:async()=>{log.push("pause");item.paused=true;},
    cancel:async()=>{log.push("cancel");item.state="interrupted";},
    resume:async()=>{log.push("resume");item.paused=false;}
  };
  return browserHandoff(chrome,native.capture,{...item},options,()=>sleep(60));
}
try{
  assert.equal(await run(1,"login.pdf",0),false);
  assert.equal(await run(2,"sample.pdf",262147),true);
  assert.deepEqual(log,["pause","resume","pause","cancel"]);
  assert.equal(Object.keys(saved).some(x=>x.startsWith("korviTransfer.")),false);
  for(let i=0;i<30 && !session.nativeProgress?.some(row=>row.finished===1);i++){
    await sleep(100);
    await native.poll();
  }
  assert.equal(session.nativeProgress?.length,1);
  assert.equal(session.nativeProgress[0].finished,1);
  const root=join(dir,"pipe-downloads");
  const files=await readdir(root,{recursive:true});
  const pdf=files.filter(name=>name.endsWith(".pdf"));
  assert.equal(pdf.length,1);
  const bytes=await readFile(join(root,pdf[0]));
  assert.equal(bytes.length,262147);
  assert.ok(bytes.every((byte,i)=>byte===i%239));
  child.stdin.end();
  assert.equal((await exited)[0],0);
  console.log("PASS Browser coordinator to native Manager, login fallback, committed receipt and exact file content");
}finally{
  if(child.exitCode===null)child.kill();
}
