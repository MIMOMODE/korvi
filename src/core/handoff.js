import {candidate} from "./capture.js";
import {problem} from "./i18n.js";

const pause=ms=>new Promise(resolve=>setTimeout(resolve,ms));
export const ledgerPrefix="korviTransfer.";
const key=entry=>ledgerPrefix+entry.batch;

async function exchange(send,payload,timeout){
  if(timeout<=0)throw problem("managerOffline");
  const reply=await send(payload,timeout);
  if(reply?.batch!==payload.batch)throw problem("handoffUnknown");
  return reply.state;
}

// A lost acknowledgement requires a read-only query using the original UUID.
// Never repeat the write when the outcome is uncertain.
async function submit(send,payload,deadline){
  try{return await exchange(send,payload,deadline-Date.now());}
  catch(error){
    if(error.rejected)throw error;
    const state=await exchange(send,{type:"captureStatus",batch:payload.batch},1400).catch(()=>null);
    if(!state || state==="missing")throw problem("handoffUnknown");
    return state;
  }
}

export async function manualHandoff(send,link,batch=crypto.randomUUID()){
  const {source,name,media}=link;
  const type=media==="youtube-mp4" || media==="youtube-mp3"?"captureYouTube":
    /^(file|hls|dash)-(mp3|mp4)$/.test(media)?"captureMediaFile":"capture";
  const state=await submit(send,{type,batch,source,name,media,provisional:false},Date.now()+20000);
  if(state!=="committed" && state!=="review")throw problem("handoffUnknown");
  return state;
}

async function lookUp(downloads,entry){
  const [current]=await downloads.search({id:entry.id});
  // An ID alone may refer to a different file after a restart.
  return current?.id===entry.id && Date.parse(current.startTime)===Date.parse(entry.startTime)?current:null;
}

async function finish(entry,browser,send){
  const {downloads,storage}=browser;
  let owned=entry.phase==="committed";
  if(entry.phase==="pending" || entry.phase==="commit"){
    let state=await exchange(send,{type:"captureAbort",batch:entry.batch},1500).catch(()=>null);
    if(!state && entry.phase==="commit"){
      // A commit can race a host disconnect. Check again before touching a
      // paused download. An unknown owner must never trigger cancellation.
      state=await exchange(send,{type:"captureStatus",batch:entry.batch},1200).catch(()=>null);
    }
    owned=state==="committed";
    if(entry.phase==="commit" && !owned && !["aborted","missing"].includes(state)){
      // Keep a durable warning until dismissed. A late commit could still
      // create a second transfer even after we have resumed the browser.
      await storage.local.set({captureWarning:true}).catch(()=>{});
    }
  }
  const item=await lookUp(downloads,entry);
  if(item?.state==="in_progress" && item.paused){
    if(owned) await downloads.cancel(entry.id);
    else await downloads.resume(entry.id);
  }else if(owned && item && ["in_progress","complete"].includes(item.state)){
    // The user may have resumed it during the commit. Leave that action
    // intact, but flag that Manager may now have a second copy.
    await storage.local.set({captureWarning:true}).catch(()=>{});
  }
  await storage.local.remove(key(entry));
  return owned;
}

// Recover if MV3 suspended the worker during a handoff. Only identifiers,
// start time and the current phase are durable. No filename or signed URL.
export async function recoverBrowser(browser,send){
  const local=browser.storage.local;
  const keys=local.getKeys?(await local.getKeys()).filter(id=>id.startsWith(ledgerPrefix)):null;
  if(keys?.length===0)return;
  const entries=await local.get(keys);
  for(const [id,entry] of Object.entries(entries)){
    if(!id.startsWith(ledgerPrefix) || !entry || id!==key(entry) || !Number.isInteger(entry.id) ||
        !Number.isFinite(Date.parse(entry.startTime)) || !/^[a-f0-9-]{36}$/.test(entry.batch) ||
        !["pausing","pending","commit","committed"].includes(entry.phase))continue;
    await finish(entry,browser,send).catch(()=>{}); // retry at the next startup or permission grant
  }
}

export async function browserHandoff(browser,send,item,allowed,delay=pause){
  const {downloads,storage}=browser;
  const {id,startTime}=item;
  const entry={batch:crypto.randomUUID(),id,startTime};
  const save=async phase=>{
    await storage.local.set({[key(entry)]:{...entry,phase}});
    entry.phase=phase;
  };
  const first=candidate(item,allowed());
  if(!first || item.paused)return false;
  const current=async paused=>{
    const live=await lookUp(downloads,entry);
    const now=candidate(live,allowed());
    return !!now && live.paused===paused && now.name===first.name &&
      now.source===first.source && now.action===first.action;
  };
  if(!await current(false))return false;
  await save("pausing");
  try{
    await downloads.pause(id);
  }catch{
    await storage.local.remove(key(entry));
    return false;
  }
  let committed=false;
  try{
    if(!await current(true))throw problem("captureGone");
    await save("pending");
    // Leave six seconds for commit, reconciliation and a potential abort.
    const deadline=Date.now()+9000;
    let state=await submit(send,{type:"capture",batch:entry.batch,source:first.source,name:first.name,
      size:Number.isSafeInteger(first.total) && first.total>0?first.total:undefined,provisional:true},deadline);
    while(state==="pending" && Date.now()<deadline && allowed().watch){
      await delay(350);
      state=await exchange(send,{type:"captureStatus",batch:entry.batch},deadline-Date.now());
    }
    if(state!=="started" || Date.now()>=deadline || !await current(true))throw problem("captureGone");
    await save("commit");
    state=await submit(send,{type:"captureCommit",batch:entry.batch},Date.now()+1900);
    if(state!=="committed")throw problem("handoffUnknown");
    committed=true;
    await save("committed");
  }catch{
    // finish() cancels any provisional job and restores the original.
    // If storage failed after commit, a positive receipt still wins.
    if(committed)entry.phase="committed";
  }
  return finish(entry,browser,send);
}
