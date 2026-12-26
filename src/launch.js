import {pageMediaWorker} from "./core/page-media.js";
import {captureWorker} from "./core/capture-worker.js";
import {createNative,reconcileTransfer} from "./core/native.js";
import {directReady} from "./core/jdownloader.js";
import {sites} from "./core/sources.js";
import {chooseLanguage,problem,msg} from "./core/i18n.js";
import {sourceURL,mirrorURL} from "./core/links.js";
import {dataNodesDirect} from "./core/datanodes.js";
import {completedAttachment,fileHost} from "./core/browser-torrent.js";
import {fromHostTab,knownHost} from "./core/article-resolver.js";
import {newJob,run} from "./core/runner.js";
import {active,chosen,autoTorrents,preferences,interrupt,rememberJob,record} from "./core/preferences.js";

import {createMonitor} from "./core/monitor.js";
import {emptyQueue,nextGame,addGames,changeQueue,recoverQueue,cacheResult} from "./core/queue.js";

let gaming=false;
const monitor=createMonitor(()=>gaming && settings.manager?{...settings,notifyExtract:false,notifyStart:false}:settings);
let line=emptyQueue(),results=[];
const popup=chrome.runtime.getURL("index.html");
const native=createNative(async status=>{
  gaming=!!status.gaming;
  let cached=false;
  for(const prior of results){
    if(reconcileTransfer(prior,status))cached=true;
  }
  if(!controller && reconcileTransfer(job,status))await save();
  else if(cached)await chrome.storage.session.set({results});
});
const pageMedia=pageMediaWorker(chrome,native);
void pageMedia.init().catch(()=>{});
const capture=captureWorker(chrome,native);
const captureReady=capture.init().catch(()=>{});
const matches=sites.map(host=>"https://"+host+"/*");
let job,settings,history,controller,timer,lastHistory=0;
let writes=Promise.resolve();

async function badge() {
  let text="",color="#4164ed";
  if(job){
    const list=chosen(job);
    const done=list.filter(directReady).length;
    if(job.phase==="jdWait") text="JD";
    else if(active(job.phase)) text=list.length ? Math.floor(done*100/list.length)+"%" : "…";
    else if(["sent","complete"].includes(job.phase)) {text="✓";color="#007764";}
    else if(job.phase==="paused") text="Ⅱ";
    else if(job.phase==="choosing") text="…";
    else {text="!";color="#a04020";}
  }
  await Promise.all([chrome.action.setBadgeBackgroundColor({color}),chrome.action.setBadgeText({text})]);
}

function snapshot() {
  // Only the browser session holds transient signed URLs and paste keys.
  return job && JSON.parse(JSON.stringify(job));
}

function save(force=true) {
  clearTimeout(timer);
  timer=null;
  const current=snapshot();
  const durable=force || Date.now()-lastHistory>=3000;
  if(durable) {
    lastHistory=Date.now();
    const queued=job && line.games.find(game=>game.id===job.id);
    if(queued){
      Object.assign(queued,record(job));
      if(!active(job.phase)) results=cacheResult(results,current);
    }
    if(job && settings.history && !job.forgotten) history=rememberJob(history,job);
  }
  const recent=history;
  writes=writes.catch(()=>{}).then(async()=>{
    try {
      await chrome.storage.session.set({current});
    } catch {
      // Do not leave a stale "running" snapshot or post without a saved checkpoint.
      if(job && job.id===current?.id){
        controller?.abort();
        job.items=[];
        job.mirrors={};
        job.mirrorPastes=[];
        job.phase="failed";
        job.problem=msg("storageError");
        await chrome.storage.session.set({current:snapshot()});
      }
      throw problem("storageError");
    }
    if(durable) {
      await chrome.storage.local.set({recent,line});
      if(results.length) await chrome.storage.session.set({results});
    }
    await badge();
  });
  return writes;
}

function update() {
  if(!timer) timer=setTimeout(()=>{timer=null;save(false).catch(console.error);},150);
}

async function init() {
  await chrome.storage.local.setAccessLevel?.({accessLevel:"TRUSTED_CONTEXTS"});
  const local=await chrome.storage.local.get(["settings","recent","line","nativePending"]);
  settings=preferences(local.settings || {language:chooseLanguage(navigator.language),manager:!!chrome.runtime.connectNative});

  history=settings.history ? (local.recent || []) : [];
  const session=await chrome.storage.session.get(["current","results"]);
  job=session.current || null;
  results=session.results || [];
  line=local.line || emptyQueue();
  await monitor.init();
  if(job && active(job.phase)) {
    interrupt(job);
    if(line.games.length) line.paused=true;
  }
  recoverQueue(line,job);
  if(job || line.games.length) await save();
  else await badge();
  if(local.nativePending)void native.poll();
}
const ready=init();
chrome.runtime.onConnect?.addListener(client=>{
  if(client.name!=="manager-view" || client.sender?.id!==chrome.runtime.id || client.sender.url!==popup)return;
  let closed=false;
  client.onDisconnect.addListener(()=>{closed=true;});
  ready.then(async()=>{
    const {nativeProgress}=await chrome.storage.session.get("nativeProgress");
    if(!closed && (settings.manager || job?.nativeBatch || nativeProgress?.length))native.watch(client);
  }).catch(()=>{});
});

// Register once per browser installation, including already-open articles.
async function register() {
  const content={id:"fg-game-action",matches,js:["src/page.js"],runAt:"document_idle",persistAcrossSessions:true};
  const registered=await chrome.scripting.getRegisteredContentScripts({ids:[content.id]});
  if(registered.length) await chrome.scripting.updateContentScripts([content]);
  else await chrome.scripting.registerContentScripts([content]);
  for(const tab of await chrome.tabs.query({url:matches})) {
    if(tab.discarded) continue;
    await chrome.scripting.executeScript({target:{tabId:tab.id},files:content.js}).catch(()=>{});
  }
}

chrome.runtime.onInstalled.addListener(async()=>{
  await ready;
  await register();
  const {reopenUpdate}=await chrome.storage.local.get("reopenUpdate");
  if(reopenUpdate) {
    await chrome.storage.local.remove("reopenUpdate");
    if(reopenUpdate.version===chrome.runtime.getManifest().version && Date.now()-reopenUpdate.time<90000)
      await chrome.action.openPopup().catch(()=>{});
  }
});
chrome.runtime.onStartup.addListener(()=>ready.then(register).catch(console.error));

async function execute(action) {
  const control=new AbortController();
  controller=control;
  control.monitor=monitor;
  control.native=native;
  // Persist a checkpoint during host countdowns that can exceed the idle timeout.
  const checkpoint=setInterval(()=>save(false).catch(console.error),20000);
  try {
    await run(job,action,control,save,update);
  } catch(error) {
    if(control.signal.aborted) {
      const waiting=job.phase==="jdWait";
      interrupt(job);
      if(waiting) {job.phase="paused";job.detail=msg("jdCancelled");}
    } else {
      job.problem=error.detail || msg("extractFailed");
      job.detail=null;
      job.phase=["jdUnknown","handoffUnknown"].includes(error.code) ? "jdUnknown" : "failed";
      if(["apiLogin","managerOffline"].includes(error.code) && nextGame(line)) line.paused=true;
    }
  } finally {
    clearInterval(checkpoint);
    clearTimeout(timer);
    timer=null;
    try {await save();}
    finally {controller=null;}
    scheduleNext();
  }
}

function start(action) {
  execute(action).catch(error=>console.error("Could not save job",error.name));
}

// Serialize queue advancement with popup commands. A new game can only
// start after the preceding controller has saved its terminal checkpoint.
async function advance(){
  if(controller) return;
  const entry=nextGame(line);
  if(!entry) return;
  job=newJob(sourceURL(entry.url),settings);
  job.id=entry.id;
  job.title=entry.title;
  start({type:"start"});
}

function scheduleNext(){
  queue=queue.then(advance).catch(()=>{line.paused=true;});
}

async function enqueue(raw){
  const count=addGames(line,raw,job);
  await chrome.storage.local.set({line});
  scheduleNext();
  return count;
}

async function openResult(id){
  const entry=line.games.find(g=>g.id===id);
  if(!entry || entry.phase==="queued") throw problem("noFiles");
  if(job?.id===id) return;
  const cached=results.find(g=>g.id===id);
  if(cached) {
    job=structuredClone(cached);
    job.restored=true;
    job.settings={...job.settings,auto:false,manager:settings.manager,remote:settings.remote};
    await save();
  } else {
    job=newJob(sourceURL(entry.url),{...settings,packs:entry.packs,extras:entry.extras,auto:false},entry);
    start({type:"restore"});
  }
}

function checkMirrors(inputs={}) {
  const result={};
  for(const key of ["filekeeper","datanodes"]){
    if(!inputs[key]?.trim()) continue;
    const url=sourceURL(inputs[key]);
    if(url.hostname!=="paste.fitgirl-repacks.site") throw problem("badList");
    result[key]=url.href;
  }
  return result;
}

function pageStatus(url) {
  return {language:settings.language,busy:!!controller || !!nextGame(line),
    queued:line.games.some(g=>g.url===url && g.phase==="queued"),phase:job?.url===url ? job.phase : "",
    submitted:job?.url===url && job.submitted};
}

async function dispatch(action,sender) {
  await ready;
  if(sender.id!==chrome.runtime.id) throw problem("badUrl");
  if(sender.url!==popup) {
    if(sender.frameId!==0 || !sender.tab?.id || !matches.includes(new URL(sender.url).origin+"/*")) throw problem("badUrl");
    const address=sourceURL(sender.url);
    if(action.type==="pageStatus") return pageStatus(address.href);
    if(action.type!=="pageStart") throw problem("badUrl");
    const entry=line.games.find(game=>game.url===address.href);
    if(entry && !controller && entry.phase!=="queued"){
      await openResult(entry.id);
    } else if(!entry && (controller || nextGame(line)) && job?.url!==address.href) {
      await enqueue(address.href);
    } else if(!entry && !controller && !(job?.url===address.href && (job.submitted || job.phase==="choosing"))) {
      job=newJob(address,settings);
      start({type:"start",tabId:sender.tab.id,pickPacks:true});
    }
    await chrome.action.openPopup({windowId:sender.tab.windowId}).catch(()=>{});
    return pageStatus(address.href);
  }

  if(action.type==="init"){
    const saved=await chrome.storage.local.get("settings");
    if(!saved.settings){
      settings=preferences({...settings,...action.legacy});
      await chrome.storage.local.set({settings});
    }
    return {job:snapshot(),history,settings,line,monitor:monitor.view()};
  }
  if(action.type==="native") return native.action(action);
  if(action.type==="queueAdd") return enqueue(action.urls);
  if(["queuePause","queueNext","queueRemove"].includes(action.type)){
    changeQueue(line,action);
    if(action.type==="queueRemove"){
      results=results.filter(g=>g.id!==action.id);
      await chrome.storage.session.set({results});
    }
    await chrome.storage.local.set({line});
    scheduleNext();
    return;
  }
  if(action.type==="poll"){
    void monitor.poll().catch(()=>{});
    return;
  }
  if(["connect","device","disconnect"].includes(action.type)){
    if(controller) throw problem("busy");
    const status=await monitor.account(action);
    settings={...settings,remote:action.type!=="disconnect"};
    await chrome.storage.local.set({settings});
    if(job) job.settings={...job.settings,manager:settings.manager,remote:settings.remote};
    return status;
  }
  if(action.type==="prefs"){
    settings=preferences({...settings,...action.patch,remote:settings.remote});
    const disarm=job?.watchTorrent && !autoTorrents(settings);
    if(disarm)delete job.watchTorrent;
    const stopAuto=job && !settings.auto && job.settings.auto;
    const stopTorrents=job && !autoTorrents(settings) && autoTorrents(job.settings);
    if(stopAuto || stopTorrents)job.settings={...job.settings,
      ...(stopAuto && {auto:false}),...(stopTorrents && {autoTorrents:false})};
    if(!settings.history) {
      history=[];
      if(job) job.forgotten=true;
      await save();
    }else if(disarm || stopAuto || stopTorrents)await save();
    await chrome.storage.local.set({settings});
    return;
  }
  if(action.type==="remove"){
    if(job && (!action.id || action.id===job.id)) job.forgotten=true;
    history=action.id ? history.filter(h=>h.id!==action.id) : [];
    await save();
    return;
  }
  if(action.type==="stop"){
    if(job?.id===action.id && job.phase!=="sending"){
      if(line.games.length) line.paused=true;
      controller?.abort();
    }
    return;
  }
  if(action.type==="retryJD") {if(job?.id===action.id) controller?.retryNow?.();return;}
  if(controller) throw problem("busy");
  if(action.type==="queueOpen") return openResult(action.id);
  if(action.type==="reset"){job=null;await save();return;}
  if(action.type==="refresh" || (action.type==="restore" && job?.id===action.id)){
    if(!job || job.id!==action.id) throw problem("noFiles");
    job=newJob(sourceURL(job.url),{...job.settings,auto:false},record(job),job.mirrors);
    start(action);
    return;
  }
  if(action.type==="start" || action.type==="restore"){
    const entry=action.type==="restore" && history.find(h=>h.id===action.id);
    if(action.type==="restore" && !entry) throw problem("badUrl");
    const needsKey=entry && new URL(entry.url).hostname==="paste.fitgirl-repacks.site";
    const address=sourceURL(needsKey ? action.url : entry?.url || action.url);
    if(needsKey && address.href.split("#")[0]!==entry.url) throw problem("badList");
    if(line.games.some(g=>g.url===address.href && g.phase==="queued")) throw problem("duplicateGame");
    const profile=entry ? {...settings,packs:entry.packs,extras:entry.extras,auto:false} : settings;
    job=newJob(address,profile,entry,checkMirrors(action.mirrors));
    start({...action,pickPacks:true});
    return;
  }
  if(!job || job.id!==action.id) throw problem("noFiles");
  const item=job.items[action.index];
  switch(action.type){
    case "fitGirlTorrent": {
      if(!settings.manager || !job.fitGirlTorrent || job.submitted || action.confirmed!==true ||
          !job.items.some(i=>i.checked && !directReady(i)))throw problem("badUrl");
      job.settings={...job.settings,manager:true};
      start({type:"fitGirlTorrent"});
      return;
    }
    case "openTorrent": {
      const source=job.reviewLinks?.find(s=>s.url===action.url);
      if(!fileHost(source) || !canFollow())throw problem("badUrl");
      delete job.watchTorrent;
      if(action.watch && await chrome.permissions.contains({permissions:["downloads"]})){
        installDownloadListener();
        job.watchTorrent={at:Date.now(),url:source.url,batch:crypto.randomUUID()};
      }
      await save();
      try{await chrome.tabs.create({url:source.url});}
      catch(error){delete job.watchTorrent;await save();throw error;}
      return;
    }
    case "verify": {
      const blocked=chosen(job).find(i=>!i.direct && i.state==="blocked");
      const tab=await chrome.tabs.create({url:blocked?.page || job.url});
      if(blocked) job.verificationTab=tab.id;
      break;
    }
    case "select":
      for(const i of action.indices) if(job.items[i]) job.items[i].checked=!!action.value;
      if(job.phase!=="choosing"){
        const selected=chosen(job);
        job.phase=selected.length && selected.every(directReady) ? "complete" :
          job.packPicker && !job.submitted && selected.every(i=>directReady(i) || i.state==="waiting") ? "choosing" : "partialJob";
      }
      break;
    case "retry":
    case "backup":
    case "send":
      if(action.type==="retry" && !job.items.length && !job.submitted && !job.restored){
        job.settings={...settings};
      }
      if(action.mirrors) job.mirrors=checkMirrors(action.mirrors);
      if(job.verificationTab!==undefined){
        const tab=await chrome.tabs.get(job.verificationTab).catch(()=>null);
        if(!tab?.url?.startsWith("https://fuckingfast.co/")) delete job.verificationTab;
      }
      if(action.type==="send"){
        job.settings={...job.settings,manager:settings.manager,remote:settings.remote};
        if(!["direct","readyOnly","page","datanodes","filekeeper"].includes(action.mode)) throw problem("badUrl");
        if(job.submitted && !action.confirmed) throw problem("tried");
      }
      start(action);
      return;
    case "opened":
      if(!item || !mirrorURL(item,"datanodes")) throw problem("dnMismatch");
      item.dnStarted=Date.now();
      break;
    case "import":
      if(!item?.dnStarted || !dataNodesDirect(action.link)) throw problem("dnMismatch");
      Object.assign(item,{direct:action.link,state:"ready",provider:"datanodes",dnIssue:"",mirrorError:""});
      job.phase=chosen(job).every(directReady) ? "complete" : "partialJob";
      job.problem=null;
      break;
    default: throw problem("badUrl");
  }
  await save();
}

// Serialize commands, but let the background task run independently of the
// message port so closing a popup cannot cancel a job or trigger a second one.
let queue=Promise.resolve();
chrome.runtime.onMessage.addListener((action,sender,respond)=>{
  if(action?.type==="pageMediaInit" || action?.type==="pageMedia"){
    pageMedia.handle(action,sender).then(respond).catch(()=>{});
    return true;
  }
  // A browser pause needs an immediate answer even if a game command is busy.
  if(["captureInfo","captureAccept","captureMedia","captureYouTube"].includes(action?.type)){
    captureReady.then(()=>capture.handle(action,sender)).then(
      data=>respond({ok:true,data}),error=>respond({ok:false,detail:error.detail || msg("captureGone")})
    ).catch(()=>{});
    return true;
  }
  queue=queue.then(()=>dispatch(action,sender)).then(
    data=>respond({ok:true,data}),error=>respond({ok:false,detail:error.detail || msg("extractFailed")})
  ).catch(()=>{});
  return true;
});

// Continue the current opted-in article when the host releases a link
// after verification. Serialize with popup actions and re-check ownership
// after observing the tab, since the queue may have advanced in that time.
function canFollow(){
  return !controller && autoTorrents(settings) && job && autoTorrents(job.settings) &&
    !job.restored && !job.review && !job.submitted && job.phase==="partialJob" && !job.items.length &&
    new URL(job.url).hostname==="dodi-repacks.site";
}
function pendingHost(tabUrl){
  if(!canFollow() || Date.now()-(job.watchTorrent?.at ?? job.time)>15*60*1000)return;
  return job.reviewLinks?.find(link=>link.url===tabUrl && link.kind==="Torrent" && knownHost(link));
}
chrome.tabs.onUpdated?.addListener(async (id,change,tab)=>{
  if(change.status!=="complete" || !tab.url)return;
  try{
    await ready;
    const source=pendingHost(tab.url);
    if(!source)return;
    const file=await fromHostTab(source,tab,true);
    if(!file)return;
    queue=queue.then(async()=>{
      const current=await chrome.tabs.get(id);
      if(current.url===tab.url && !current.pendingUrl && pendingHost(tab.url)===source)
        start({type:"hostReady",file});
    }).catch(()=>{});
  }catch{/* Closing or navigating the host leaves manual retry available. */}
});
// Optional downloads permission is requested only on the matching host
// action. Filter by event ID, filename and start time before reading a record.
function downloadCompleted(delta){
  if(delta.state?.current!=="complete")return;
  queue=queue.then(async()=>{
    await ready;
    if(!job?.watchTorrent)return;
    const source=pendingHost(job.watchTorrent.url);
    if(!source)return;
    const batch=await completedAttachment(job,source,delta.id);
    if(batch && pendingHost(source.url)===source)start({type:"browserTorrent",batch});
  }).catch(()=>{});
}
function installDownloadListener(){
  const event=chrome.downloads?.onChanged;
  if(event && !event.hasListener(downloadCompleted))event.addListener(downloadCompleted);
}
installDownloadListener();
ready.then(scheduleNext).catch(()=>{});
chrome.alarms?.onAlarm.addListener(event=>{
  if(event.name==="native-retry") ready.then(()=>native.poll()).catch(()=>{});
  if(event.name===monitor.alarm) ready.then(()=>monitor.poll()).catch(()=>{});
});
chrome.notifications?.onClicked.addListener(()=>chrome.action.openPopup().catch(()=>{}));
