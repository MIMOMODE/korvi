import {prepareFitGirl} from "./fitgirl.js";
import {gameURL} from "./sources.js";
import {knownHost,resolveArticle} from "./article-resolver.js";
import {sourceURL,extract,addMirrorPaste,mirrorURL} from "./links.js";
import {recoverFileKeeper} from "./filekeeper.js";
import {importWindow,recoverDataNodes} from "./datanodes.js";
import {resolveBatch} from "./host.js";
import {directReady,exportText,sendToJD} from "./jdownloader.js";
import {chosen,applyPreferences,automaticReady,autoTorrents} from "./preferences.js";
import {msg,problem} from "./i18n.js";

async function readGameTab(url,gameTab) {
  if (!gameURL(url)) return;
  try {
    const tabs = gameTab !== undefined ? [await chrome.tabs.get(gameTab)] :
      await chrome.tabs.query({url:url.origin+"/*",currentWindow:true});
    const match = tabs.find(t=>{
      try {return t.status === "complete" && sourceURL(t.url).href === url.href;} catch {return false;}
    });
    if (!match) return;
    const [res] = await chrome.scripting.executeScript({
      target:{tabId:match.id},
      func:()=>{
        const selector=location.hostname==="online-fix.me"?'[itemprop="articleBody"]':"article .entry-content";
        const post=document.querySelector(selector);
        if(!post || document.querySelectorAll(selector).length!==1)return;
        const node=post.closest("article") || post;
        const title=document.querySelector("h1")?.outerHTML || "";
        return {url:location.href,html:title+node.outerHTML};
      }
    });
    if (res?.result && sourceURL(res.result.url).href === url.href) return res.result.html;
  } catch { /* Une fiche fermée ou en cours de chargement sera lue par HTTPS. */ }
}

export function newJob(url,settings,entry,mirrors={}) {
  return {id:entry?.id || crypto.randomUUID(),url:url.href,title:entry?.title || url.hostname,
    meta:entry?.meta,time:Date.now(),phase:"reading",items:[],settings,submitted:!!entry?.submitted,restored:!!entry,
    overrides:entry?.overrides || {},review:!!entry?.review,mirrors,mirrorPastes:[],warnings:[]};
}

async function waitForCollector(job,signal,control,save) {
  job.phase="jdWait";
  job.retryAt=Date.now()+3000;
  await save();
  return new Promise(resolve=>{
    const timer=setTimeout(finish,3000);
    function finish() {
      signal.removeEventListener("abort",finish);
      clearTimeout(timer);
      control.retryNow=null;
      resolve();
    }
    signal.addEventListener("abort",finish,{once:true});
    control.retryNow=finish;
    if (signal.aborted) finish();
  });
}

export async function send(job,mode,control,save) {
  const signal=control.signal;
  const list=chosen(job).filter(item=>mode!=="readyOnly" || directReady(item));
  const text=job.settings.manager?null:exportText(list,mode,{forJDownloader:true});
  job.detail=null;
  job.problem=null;
  job.phase="sending";
  job.sendCount=list.length;
  await save();
  const onPosting=async()=>{
    job.submitted=true;
    job.phase="sending";
    await save();
  };
  if(job.settings.manager){
    await control.native.submit(job,list,mode,onPosting);
  } else {
    delete job.nativeBatch;
    if(job.settings.remote)await control.monitor.submit(job,text,onPosting);
    else {
      await sendToJD(text,{signal,onPosting,waitForRetry:()=>waitForCollector(job,signal,control,save)});
      await control.monitor?.notify("notifyStart","acceptedJD",job.title,job.id);
    }
  }
  job.phase="sent";
}

async function fill(job,queue,control,update,status) {
  const {signal}=control;
  const wanted=queue.filter(i=>!i.direct && i.checked);
  if(!wanted.length) return;
  job.phase="recovering";
  for(const item of wanted) {
    item.dnIssue=item.mirrorError="";
    item.mirrorIssue=undefined;
  }
  for(const provider of ["filekeeper","datanodes"]) {
    const raw=job.mirrors[provider];
    const lists=raw ? [raw] : job.mirrorPastes.filter(([,key])=>key===provider).map(([url])=>url);
    for (const paste of lists) {
      if (!raw && (job.settings.mirrors || wanted.every(i=>mirrorURL(i,provider)))) break;
      try {await addMirrorPaste(paste,wanted,signal,provider);}
      catch(error) {
        signal.throwIfAborted();
        job.mirrorProblem=error.detail || msg("noMatch");
      }
    }
  }
  await recoverFileKeeper(wanted,signal,update,status);
  signal.throwIfAborted();
  await recoverDataNodes(wanted,signal,update,status);
}

export async function run(job,action,control,save,update) {
  delete job.watchDN;
  delete job.dnSendUntil;
  const {signal}=control;
  const status=message=>{
    job.detail=message;
    job.waitUntil=message.key==="fkWait" ? Date.now()+1000*Number(message.args[0]) : null;
    update();
  };
  job.problem=job.detail=job.mirrorProblem=null;
  if(action.type==="browserTorrent"){
    job.phase="sending";
    job.sendCount=1;
    await save();
    await control.native.post(job,action.batch,async()=>{
      job.submitted=true;
      await save();
    });
    job.attachmentName=action.batch.name;
    delete job.watchTorrent;
    job.warnings=[];
    job.phase="sent";
    return;
  }
  if(action.type==="fitGirlTorrent"){
    // Only the confirmed popup action can replace a blocked archive selection.
    const item=job.fitGirlTorrent;
    job.phase="sending";job.sendCount=1;
    await save();
    await control.native.submit(job,[item],"direct",async()=>{
      job.submitted=true;
      await save();
    });
    job.items=[item];job.warnings=[];job.noLanguage=false;delete job.fitGirlTorrent;
    job.phase="sent";return;
  }
  // The primary button on the pack picker resolves only the user's
  // selection. Never send a partial batch as a side effect of a retry.
  const prepareAndSend=action.type==="send" && action.mode==="direct" && job.packPicker &&
    chosen(job).some(i=>!directReady(i));
  if(action.type==="send" && !prepareAndSend) return send(job,action.mode,control,save);
  if(!job.items.length) {
    const url=sourceURL(job.url);
    job.phase="reading";
    await save();
    // Preserve this extraction's resolved host identities across a retry.
    // Durable history contains neither host pages nor transient torrent URLs.
    const retryHosts=url.hostname==="dodi-repacks.site" && !job.submitted && !job.restored &&
      ["retry","hostReady"].includes(action.type) && job.reviewLinks?.some(knownHost);
    let data;
    if(retryHosts){
      data={title:job.title,meta:job.meta,items:action.type==="hostReady"?[action.file]:[],
        reviewLinks:structuredClone(job.reviewLinks),warnings:[]};
    }else{
      const live=await readGameTab(url,action.tabId);
      signal.throwIfAborted();
      data=await extract(url,signal,status,live,job.settings.mirrors);
    }
    signal.throwIfAborted();
    if(data.items.length>3000) throw problem("largeReply");
    job.title=String(data.title).slice(0,350);
    job.meta=data.meta;
    job.fitGirlTorrent=data.fitGirlTorrent;
    job.reviewLinks=data.reviewLinks;
    // Discovery must work without enabling transfers. A restored job can
    // refresh sources when explicitly retried but can never auto-submit.
    const auto=autoTorrents(job.settings) && !job.restored && !job.submitted && !job.review;
    const discover=!data.items.length && (!job.restored || ["retry","refresh"].includes(action.type));
    if((auto || discover) && !job.submitted){
      job.warnings=[];
      await resolveArticle(data,url,signal,status,undefined,auto,job.settings.manager?control.native?.resolveOnline:undefined);
      signal.throwIfAborted();
      job.reviewLinks=data.reviewLinks;
    }
    job.items=data.items;
    job.mirrorPastes=data.mirrorPastes || [];
    job.warnings=data.warnings || [];
    job.listFailure=data.listFailure;
    job.onlyMirrorFailure=data.onlyMirrorFailure;
    // A single explicitly requested file takes precedence over pack defaults.
    const profile=url.hostname==="fuckingfast.co" ? {packs:[],extras:true} : job.settings;
    job.noLanguage=applyPreferences(job.items,profile,job.overrides);
    const torrents=job.items.filter(i=>i.torrent);
    if(torrents.length){
      const only=torrents.length===job.items.length;
      for(const t of torrents)t.checked=t.preferred=only && t===torrents[0];
      if(torrents.length>1 || !only) job.warnings.push(msg("torrentChoice"));
    }
    if(job.review) job.warnings.push(msg("pendingReview"));
    job.overrides={};
    prepareFitGirl(job);
    if(job.excluded && !job.items.length)throw problem("managerFileType");
    if(job.packPicker && action.pickPacks){
      job.phase="choosing";
      job.detail=null;
      // This foreground choice replaces auto-start for this job only.
      job.settings={...job.settings,auto:false};
      return;
    }
  }
  job.phase="resolving";
  job.detail=null;
  await save();
  const selected=chosen(job);
  const queue=action.index===undefined ? selected : selected.filter(i=>i===job.items[action.index]);
  const backup=action.type==="backup";
  for(const item of queue){
    if(item.direct && !directReady(item)){
      item.direct=null;
      item.state="failed";
      delete item.provider;
    }
  }
  if(!backup){
    const stop=await resolveBatch(queue,signal,update,job.verificationTab,seconds=>{
      job.detail=seconds?msg("ffCooldown",seconds):null;
      update();
    });
    if(action.index===undefined)job.deferredReason=stop?.state;
  }
  signal.throwIfAborted();
  if(backup || job.settings.mirrors || job.items.every(i=>i.onlyMirror)){
    await fill(job,queue,control,update,status);
  }
  signal.throwIfAborted();
  job.detail=null;
  job.phase=selected.length && selected.every(directReady) ? "complete" : "partialJob";
  if(!job.notified || job.notified!==job.phase){
    job.notified=job.phase;
    await control.monitor?.notify("notifyExtract",job.phase==="complete"?"extractDone":"partialJob",job.title,job.id);
    signal.throwIfAborted();
  }
  // Only an explicit Start on this selection may continue after a browser
  // verification. A link-only extraction, retry or restored job cannot send.
  if(prepareAndSend && job.phase==="partialJob" && job.settings.manager &&
     !job.submitted && !job.restored && !job.review &&
     selected.some(i=>!directReady(i) && mirrorURL(i,"datanodes"))){
    job.dnSendUntil=Date.now()+importWindow;
  }
  if((prepareAndSend && job.phase==="complete") || automaticReady(job))
    await send(job,"direct",control,save);
}
