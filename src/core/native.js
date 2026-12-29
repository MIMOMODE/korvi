import {articleURL,externalLink} from "./sources.js";
import {msg,problem} from "./i18n.js";
import {outputLink,missingLinks,fileLabel} from "./jdownloader.js";
import {mirrorURL} from "./links.js";
import {resolvePart} from "./host.js";
import {recoverFileKeeper} from "./filekeeper.js";
import {dataNodesOnlyReady,recoverDataNodes} from "./datanodes.js";

const host="com.mimomode.korvi";
const reasons=new Set(["FileName","FileType","MissingSource","Duplicate","InvalidLink","InvalidTorrent",
  "UnsafeTorrent","TorrentMismatch","MissingTorrent","Host","NoPeers","Disk","QueueFull","InvalidBatch",
  "Schedule","Integrity","Network"]);
export const managerIssueKey=code=>reasons.has(code)?"manager"+code:null;

function fileProblem(key,files,index){
  const reason=msg(key);
  const file=Number.isInteger(index) && files?.[index-1];
  return file ? problem("managerFileProblem",index,files.length,fileLabel(file),reason) :
    problem("managerProblem",reason);
}

// Only a definite, explicit refusal makes it safe to clear the submission flag.
// Never show arbitrary native error fields or include signed URLs in diagnostics.
function rejection(reply,payload){
  if(["captureYouTube","captureMediaFile"].includes(payload.type) && reply.reason==="Duplicate")
    return Object.assign(problem("youtubeDuplicate"),{rejected:true});
  const key=managerIssueKey(reply.reason);
  const files=payload.files || (payload.type==="addBrowserTorrent"?[payload]:null);
  const error=key ? fileProblem(key,files,reply.index) : problem("managerRejected");
  error.rejected=true;
  return error;
}

export function makeBatch(job,list,mode){
  const only=mode==="dnOnly";
  if(!only && !["direct","readyOnly"].includes(mode)) throw problem("nativeDirect");
  if(!list.length) throw problem("choose");
  if(list.length>3000) throw problem("managerInvalidBatch");
  const names=new Set(),links=new Map();
  const files=list.map((item,index)=>{
    if(only && !dataNodesOnlyReady(item))throw problem("dnMismatch");
    const link=outputLink(item,"direct");
    if(!link) throw missingLinks(list);
    if(typeof item.name!=="string" || !item.name.trim())throw fileProblem("managerFileName",list,index+1);
    const key=item.name.toLowerCase();
    if(names.has(key)){
      const error=fileProblem("managerDuplicate",list,index+1);
      error.code="invalidLink"; // Keep the existing validation code for callers.
      throw error;
    }
    names.add(key);
    if(links.has(link))throw problem("duplicateLink",fileLabel(links.get(link)),fileLabel(item));
    links.set(link,item);
    if(item.alternates?.some(raw=>!item.external || item.torrent || !externalLink(raw))) throw problem("invalidLink");
    let page;
    try{page=new URL(item.page);}
    catch{throw fileProblem("managerInvalidLink",list,index+1);}
    const renew=page.origin==="https://fuckingfast.co" && /^\/(?:f\/)?[\w-]{4,80}\/?$/.test(page.pathname);
    // Start is itself an explicit transfer request. Disabling automatic
    // submission does not turn a clean article into a manual import.
    let automaticArticle;
    if(item.torrent && item.external && list.length===1 && job.url && job.settings.manager &&
       !job.review && !job.restored && !job.submitted && !job.warnings?.length){
      const source=new URL(job.url);
      if(articleURL(source) && source.protocol==="https:" && !source.port && !source.username && !source.password)
        automaticArticle=source.href;
    }
    if(item===job.fitGirlTorrent && list.length===1 && job.settings.manager && !job.submitted &&
        /^https:\/\/fitgirl-repacks\.site\/[\w-]+\/$/.test(job.url) &&
        item.torrent && item.external && /^[a-f0-9]{40}$/.test(item.infoHash) &&
        link==="magnet:?xt=urn:btih:"+item.infoHash)automaticArticle=job.url;
    return {name:item.name,automaticArticle,sources:[link,...(item.alternates || [])],sha256:item.sha256,
      page:!only && renew?page.href:null,
      fileKeeper:!only && (job.settings.mirrors || item.provider==="filekeeper")?mirrorURL(item,"filekeeper"):null,
      dataNodes:job.settings.mirrors || item.provider==="datanodes"?mirrorURL(item,"datanodes"):null,
      torrent:!!item.torrent,infoHash:item.infoHash,catalogBytes:automaticArticle?item.catalogBytes:undefined,
      selection:automaticArticle?item.selection:undefined,notify:job.settings.notifyStart};
  });
  const payload={type:"add",batch:crypto.randomUUID(),title:job.title,files};
  // Reject before the bridge's frame limit can turn an oversize message
  // into an ambiguous timeout. Never silently split an atomic batch.
  if(new TextEncoder().encode(JSON.stringify(payload)).byteLength>8*1024*1024)throw problem("managerInvalidBatch");
  return payload;
}

export async function renewLink(data){
  const signal=AbortSignal.timeout(120000);
  const item={name:data.name,page:data.page,checked:true,state:"waiting",
    mirrors:{filekeeper:data.fileKeeper,datanodes:data.dataNodes}};
  if(data.dataNodes && !data.fileKeeper && !data.page){
    await recoverDataNodes([item],signal,()=>{},()=>{});
    return dataNodesOnlyReady(item)?item.direct:null;
  }
  const attempts=[
    async()=>{if(item.page) Object.assign(item,await resolvePart(item,signal));},
    ()=>recoverFileKeeper([item],signal,()=>{},()=>{}),
    ()=>recoverDataNodes([item],signal,()=>{},()=>{})
  ];
  // Resolving the same rejected link first can exhaust a large batch without
  // ever checking its working mirror. Older managers only send a retry count.
  const order=data.failedHost==="FuckingFast" ? [1,2,0] :
    data.failedHost==="DataNodes" ? [1,0,2] :
    [0,1,2].map(i=>(i+(data.renewals || 0))%3);
  for(const i of order){
    try{await attempts[i]();}catch{signal.throwIfAborted();}
    if(item.direct)break;
  }
  return outputLink(item,"direct") || null;
}

// A successful write to a native port is not a receipt. Check the manager's
// persisted batch ID, including queues larger than the 80-row progress view.
export function confirmsBatch(status,batch){
  const row=status?.progress?.find(item=>item.batch===batch.batch);
  if(Array.isArray(status?.batches) && !status.batches.includes(batch.batch))return false;
  if(!row)return status?.progress?.length>=80 && status.batches?.includes(batch.batch)===true;
  return row.state!=="Cancelled" && row.count===(batch.files?.length ?? 1);
}

// Clear a handoff only on confirmation from the desktop queue. A missing
// bridge, a truncated progress page or a pending submission is not a deletion.
export function reconcileTransfer(job,status){
  if(!job?.nativeBatch || job.phase!=="sent")return false;
  const row=status.progress.find(item=>item.batch===job.nativeBatch);
  const removed=status.batches?!status.batches.includes(job.nativeBatch):status.progress.length<80 && !row;
  if(!removed && row?.state!=="Cancelled")return false;
  delete job.nativeBatch;
  job.settings={...job.settings,auto:false,autoTorrents:false};
  job.submitted=false;
  if(job.attachmentName){delete job.attachmentName;job.phase="partialJob";return true;}
  job.phase=job.items.every(i=>!i.checked || i.direct)?"complete":"partialJob";
  return true;
}

// Countdown and metadata verification use a separate short-lived process.
// A slow share must not block the manager's pause, cancel or progress port.
async function resolveOnline(request,signal){
  signal.throwIfAborted();
  return new Promise((resolve,reject)=>{
    let port;
    try{port=chrome.runtime.connectNative(host);}catch{reject(problem("managerOffline"));return;}
    const timeout=setTimeout(()=>finish(null,problem("onlineFailed")),60000);
    const abort=()=>finish(null,signal.reason);
    function finish(result,error){
      clearTimeout(timeout);
      signal.removeEventListener("abort",abort);
      port.onMessage.removeListener(reply);
      port.onDisconnect.removeListener(disconnected);
      port.disconnect();
      if(error)reject(error);else resolve(result);
    }
    function reply(message){
      if(message?.ok)finish(message.result);
      else finish(null,problem(message?.error==="Rejected"?"updateManager":"onlineFailed"));
    }
    function disconnected(){void chrome.runtime.lastError;finish(null,problem("managerOffline"));}
    signal.addEventListener("abort",abort,{once:true});
    port.onMessage.addListener(reply);
    port.onDisconnect.addListener(disconnected);
    try{port.postMessage({type:"resolveOnline",...request});}catch{disconnected();}
  });
}

export function createNative(onSync=()=>{}){
  const viewers=new Set();
  let lastProgress,background=false,cleared=false;
  function idle(){
    const current=tail;
    if(!requests.size && !viewers.size && !polling && port){
      current.finally(()=>{
        if(tail===current && !viewers.size && !requests.size && !polling){
          port?.disconnect();port=undefined;
        }
      });
    }
  }
  function watch(client){
    viewers.add(client);
    client.onDisconnect.addListener(()=>{
      viewers.delete(client);
      if(!viewers.size){
        if(background)chrome.alarms?.create("native-retry",{delayInMinutes:0.5});
        clearTimeout(timer);timer=undefined;
        idle();
      }
    });
    void poll();
  }
  let port,timer,tail=Promise.resolve(),polling=false,again=false;
  const requests=new Set();
  // Keep the listener between requests too. A popup can outlive the native
  // host. Only the next unsent message may open a new port, never replay add.
  let interrupted;
  function connect(){
    const current=chrome.runtime.connectNative(host);
    current.onDisconnect.addListener(()=>{
      void chrome.runtime.lastError;
      if(port!==current)return;
      port=undefined;
      interrupted?.();
    });
    return current;
  }
  function send(payload,deadline=Infinity){
    const run=()=>new Promise((resolve,reject)=>{
      if(Date.now()>=deadline){reject(problem("managerOffline"));return;}
      let current;
      try{current=port ||= connect();}
      catch{reject(problem("managerOffline"));return;}
      const timeout=setTimeout(()=>{end();current.disconnect();},Math.min(25000,Math.max(1,deadline-Date.now())));
      function end(reply){
        clearTimeout(timeout);
        current.onMessage.removeListener(end);
        interrupted=undefined;
        if(!reply) port=undefined;
        if(reply?.ok) resolve(reply.result);
        else reject(reply?.error==="Rejected"?rejection(reply,payload):problem("managerOffline"));
      }
      // tail serializes sends, so at most one reply is outstanding.
      interrupted=end;
      current.onMessage.addListener(end);
      try{current.postMessage(payload);}catch{end();}
    });
    const p=tail.then(run);
    tail=p.catch(()=>{});
    return p;
  }
  async function publishProgress(status){
    const live=status.progress.filter(row=>row.state!=="Cancelled");
    const serialized=JSON.stringify(live);
    if(serialized!==lastProgress){
      await chrome.storage.session.set({nativeProgress:live});
      lastProgress=serialized;
    }
    return live;
  }
  async function poll(){
    if(polling){again=true;return;}
    polling=true;
    clearTimeout(timer);timer=undefined;
    try{
      const status=await send({type:"poll"});
      const live=await publishProgress(status);
      await onSync(status);
      for(const data of status.renew){
        if(requests.has(data.id)) continue;
        requests.add(data.id);
        renewLink(data).catch(()=>null).then(source=>send({type:"renew",id:data.id,source}))
          .catch(()=>{}).finally(()=>{requests.delete(data.id);if(!requests.size)void poll();});
      }
      const pending=status.pending || requests.size;
      background=!!pending || live.some(p=>["Review","Paused"].includes(p.state));
      if(!background && !again && !cleared){
        await chrome.storage.local.remove("nativePending");
        await chrome.alarms?.clear("native-retry");
        cleared=true;
      }
      if(background)cleared=false;
      if(viewers.size && (pending || live.length)){
        timer=setTimeout(poll,status.gaming?3500:pending?2000:4000);
      }else if(background){
        await chrome.alarms?.create("native-retry",{delayInMinutes:pending?0.5:1});
      }
    } catch{
      port?.disconnect();port=undefined;
      background=false;lastProgress=undefined;
      await chrome.storage.session.set({nativeProgress:[]});
      if((await chrome.storage.local.get("nativePending")).nativePending){
        await chrome.alarms?.create("native-retry",{delayInMinutes:1});
      }
    } finally{
      polling=false;
      idle();
      if(again){again=false;void poll();}
    }
  }
  async function submit(job,list,mode,onPosting){
    return post(job,makeBatch(job,list,mode),onPosting);
  }
  async function post(job,batch,onPosting){
    // Confirm that the native bridge works before committing a submission.
    const status=await send({type:"status"});
    if((batch.files?.some(f=>f.automaticArticle?.startsWith("https://fitgirl-repacks.site/")) && !status.fitGirlMagnet) ||
      (job.items?.some(item=>item.onlineShare) && !status.onlineShare) ||
      (batch.type==="addBrowserTorrent" && !status.browserTorrent) ||
      (batch.files?.some(f=>f.catalogBytes) && !status.catalogMagnet) ||
      (batch.files?.some(f=>f.selection) && !status.selectiveRepack) ||
      (batch.files?.some(f=>f.selection?.audioOnly) && !status.audioPacks) ||
      (batch.files?.some(f=>f.torrent && new URL(f.sources[0]).hostname==="filekeeper.net") && !status.fileKeeperTorrent))throw problem("updateManager");
    const previous=job.nativeBatch,submitted=!!job.submitted;
    job.nativeBatch=batch.batch;
    await onPosting();
    cleared=false;
    await chrome.storage.local.set({nativePending:true});
    try{
      await send(batch);
    }catch(error){
      if(error.rejected){
        job.submitted=submitted;
        if(previous)job.nativeBatch=previous;
        else delete job.nativeBatch;
        void poll();
        throw error;
      }
      // An interrupted reply can still mean the manager saved the transfer.
      // Reconnect for a read-only check. Never replay an add automatically.
    }
    const receipt=await send({type:"poll"}).catch(()=>null);
    if(!confirmsBatch(receipt,batch)){
      void poll();
      throw problem("handoffUnknown");
    }
    await publishProgress(receipt);
    void poll();
  }
  async function action(command){
    if(!["show","pause","resume","cancel","retry"].includes(command.operation)) throw problem("badUrl");
    await send({type:command.operation,batch:command.batch});
    cleared=false;
    await chrome.storage.local.set({nativePending:true});
    void poll();
  }
  // An older Manager must never interpret a watch page as a direct video file.
  async function supports(key){
    try{return (await send({type:"status"},Date.now()+12000))?.[key]===true;}
    finally{idle();}
  }
  // Share the existing serialized port with game transfers. If a request
  // spends its whole lifetime queued it must never take effect afterwards.
  async function capture(payload,timeout=12000){
    if(!["capture","captureYouTube","captureMediaFile","captureStatus","captureAbort","captureCommit"].includes(payload.type))throw problem("badUrl");
    let clock;
    try{
      const result=await Promise.race([send(payload,Date.now()+timeout),
        new Promise((_,reject)=>{clock=setTimeout(()=>reject(problem("managerOffline")),timeout);})]);
      if(!result || result.batch!==payload.batch)throw problem("handoffUnknown");
      if(["committed","review"].includes(result.state)){
        cleared=false;
        await chrome.storage.local.set({nativePending:true}).catch(()=>{});
        void poll();
      }
      return result;
    }finally{clearTimeout(clock);idle();}
  }
  return {poll,submit,post,action,watch,resolveOnline,capture,
    supportsYouTube:()=>supports("youTube"),supportsMediaFile:()=>supports("mediaFile")};
}
