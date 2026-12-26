import {t,language} from "../core/i18n.js";
import {active} from "../core/preferences.js";
import {coverURL} from "../core/links.js";
import {label} from "./files.js";
import {accountPermission} from "../core/myjd.js";

const $=id=>document.getElementById(id);
const element=(tag,cls,text)=>{
  const node=document.createElement(tag);
  if(cls) node.className=cls;
  if(text) node.textContent=text;
  return node;
};
let line={games:[],paused:false},monitor={devices:[],transfers:[]};
let job,settings,clock,accountBusy=false;

function friendlyTitle(title){
  return title.split(/\s+[–—-]\s+(?=v\d|build\b)/i)[0] || title;
}

function paintCover(img,game){
  const src=coverURL(game.meta?.cover) || "assets/volumes.svg";
  if(img.dataset.source===src) return;
  img.dataset.source=src;
  img.classList.toggle("fallback",src.startsWith("assets/"));
  img.onerror=()=>{
    img.onerror=null;
    img.classList.add("fallback");
    img.src="assets/volumes.svg";
  };
  img.referrerPolicy="no-referrer";
  img.src=src;
}

function bytes(value){
  const units=["B","KiB","MiB","GiB","TiB"];
  let i=0;
  while(value>=1024 && i<units.length-1){value/=1024;i++;}
  return value.toLocaleString(language,{maximumFractionDigits:i?1:0})+" "+units[i];
}

export function duration(seconds){
  if(seconds==null) return t("timeUnknown");
  const h=Math.floor(seconds/3600);
  const m=Math.floor(seconds%3600/60);
  return t("etaJD",[...(h?[h]:[]),m,seconds%60].map(s=>String(s).padStart(2,"0")).join(":"));
}

function transferRow(data,withTitle){
  const box=element("div","transfer");
  if(withTitle) box.append(element("strong","transferTitle",friendlyTitle(data.title)));
  const row=element("div","line");
  const offline=monitor.problemKey && data.state!=="downloadDone";
  const percent=data.total>0 ? Math.min(100,100*data.loaded/data.total) : null;
  row.append(element("span","transferState",offline ? t(monitor.problemKey) : t(data.state)));
  if(percent!=null) row.append(element("strong","",percent.toFixed(1)+"%"));
  box.append(row);
  if(data.total || data.loaded || data.state==="downloading"){
    const meter=element("progress");
    meter.max=100;
    if(percent!=null) meter.value=percent;
    meter.setAttribute("aria-label",t("transfers"));
    const stats=element("div","line transferStats");
    stats.append(element("bdi","",bytes(data.loaded)+(data.total?" / "+bytes(data.total):"")));
    if(!offline && data.state==="downloading"){
      stats.append(element("bdi","",bytes(data.speed)+"/s"),element("span","",duration(data.eta)));
    }
    box.append(meter,stats);
  }
  return box;
}

function renderTransfers(){
  const current=monitor.transfers.find(x=>x.id===job?.id);
  $("currentTransfer").hidden=!current;
  $("currentTransfer").replaceChildren(...(current?[transferRow(current,false)]:[]));
  $("transferSection").hidden=!monitor.transfers.length;
  $("transferList").replaceChildren(...monitor.transfers.map(item=>transferRow(item,true)));
}

function queueRow(entry,index,first){
  const current=entry.id===job?.id;
  const game=current ? job : entry;
  const row=element("div","queueRow");
  row.dataset.id=entry.id;
  const pending=entry.phase==="queued";
  const running=active(game.phase);
  row.classList.toggle("live",running);
  const image=element("img","thumbnail");
  image.alt="";
  image.loading="lazy";
  paintCover(image,game);
  const info=element("div","info");
  const title=element("strong","",friendlyTitle(game.title));
  title.dir="auto";
  title.title=game.title;
  const state=element("div","date",label(game.phase,game.native || game.nativeBatch));
  const download=monitor.transfers.find(item=>item.id===entry.id);
  if(download && !monitor.problemKey && (download.state==="downloading" || download.state==="downloadDone")){
    state.textContent=t(download.state);
    if(download.total) state.append(" · "+Math.min(100,100*download.loaded/download.total).toFixed(1)+"%");
    if(download.state==="downloading" && download.eta!=null) state.append(" · "+duration(download.eta));
  } else if(entry.total) state.append(" · "+entry.ready+"/"+entry.total);
  info.append(title,state);
  row.append(image,info);
  function add(type,key,symbol,disabled=false){
    const button=element("button",symbol?"icon":"mini",symbol || t(key));
    button.title=t(key);
    button.setAttribute("aria-label",t(key)+" "+game.title);
    button.dataset.action=type;
    button.disabled=disabled;
    row.append(button);
  }
  if(pending && first!==index) add("queueNext","queueNext","↑");
  if(!pending) add("queueOpen","queueView","",!current && active(job?.phase));
  if(!running) add("queueRemove","remove","×");
  return row;
}

function renderLine(){
  const games=line.games;
  const waiting=games.filter(g=>g.phase==="queued").length;
  const first=games.findIndex(g=>g.phase==="queued");
  $("queueCount").textContent=waiting;
  $("queueCount").hidden=!waiting;
  $("pendingCount").textContent=games.length ? t("queueLine",waiting) : t("queueNothing");
  $("queuePause").hidden=!waiting && !line.paused;
  $("queuePause").textContent=t(line.paused?"queueGo":"queueStop");
  const key=JSON.stringify([language,games,job?.id,job?.phase,job?.title,monitor.transfers,monitor.problemKey]);
  if($("queueList").lastKey===key) return;
  $("queueList").lastKey=key;
  $("queueList").replaceChildren(...games.map((game,i)=>queueRow(game,i,first)));
}

function renderConnection(){
  const device=monitor.devices.find(d=>d.id===monitor.selected);
  const state=monitor.problemKey ? t(monitor.problemKey) : device?.name ||
    t(settings.remote || monitor.devices.length?"apiLogin":"apiHint");
  $("openAccount").textContent="JDownloader · "+state;
  $("accountState").textContent=state;
  $("account").querySelector("summary").textContent=t("apiTitle")+(device?" · "+device.name:"");
  const managerMode=settings.autoTorrents===settings.auto ?
    (settings.auto?t("queueAuto","Korvi Manager"):t("queueMode")) :
    t(settings.autoTorrents?"queueTorrents":"queueArchives");
  $("queueMode").textContent=settings.manager ? managerMode : settings.remote && !device ? t("apiLogin") :
    settings.auto ? t("queueAuto",device?.name || "JDownloader") : t("queueMode");
  $("signin").hidden=!!monitor.devices.length && monitor.problemKey!=="apiLogin";
  $("disconnect").hidden=!settings.remote && !monitor.devices.length;
  const select=$("device");
  select.hidden=!monitor.devices.length;
  const key=JSON.stringify([language,monitor.devices,monitor.selected]);
  if(select.lastKey!==key){
    select.lastKey=key;
    const placeholder=new Option(t("apiDevice"),"");
    placeholder.disabled=true;
    select.replaceChildren(placeholder,...monitor.devices.map(d=>new Option(d.name,d.id)));
    select.value=monitor.selected;
  }
  for(const id of ["connect","device","disconnect"]) $(id).disabled=active(job?.phase) || accountBusy;
}

function tick(){
  const retry=job?.phase==="jdWait";
  const seconds=Math.max(0,Math.ceil(((retry?job.retryAt:job?.waitUntil)-Date.now())/1000));
  $("waitTime").hidden=!(seconds && job?.phase==="recovering" && job?.detail?.key==="fkWait");
  if(!$("waitTime").hidden) $("waitTime").textContent=t("remaining",seconds);
  $("jdClock").textContent=retry ? seconds ? t("retryTime",seconds) : t("checkingJD") : "";
}

export function companion(data){
  if(data.line) line=data.line;
  if(data.monitor) monitor=data.monitor;
  if(data.settings) settings=data.settings;
  if("job" in data) job=data.job;
  if(!settings) return;
  $("notifyExtract").checked=settings.notifyExtract;
  $("notifyStart").checked=settings.notifyStart;
  if(job){
    const meta=job.meta || {};
    paintCover($("cover"),job);
    $("game").textContent=friendlyTitle(job.title);
    const date=meta.published && new Date(meta.published+"T12:00:00").toLocaleDateString(language,
      {year:"numeric",month:"short",day:"numeric"});
    $("releaseInfo").textContent=[meta.version,meta.number,date && t("postDate",date)].filter(Boolean).join(" · ");
    $("identity").classList.toggle("skeleton",job.phase==="reading");
  }
  $("results").classList.toggle("working",active(job?.phase));
  $("results").classList.toggle("submitted",job?.phase==="sent");
  renderLine();
  renderConnection();
  if($("currentTransfer").lastID!==job?.id || data.monitor || $("currentTransfer").lang!==language){
    $("currentTransfer").lang=language;
    $("currentTransfer").lastID=job?.id;
    renderTransfers();
  }
  clearInterval(clock);
  tick();
  if(job?.phase==="jdWait" || (job?.waitUntil && job.phase==="recovering")) clock=setInterval(tick,500);
}

export function bindCompanion(command,configure,showPanel,feedback){
  $("addGames").onsubmit=async event=>{
    event.preventDefault();
    $("enqueue").disabled=true;
    $("enqueue").setAttribute("aria-busy","true");
    try{
      const count=await command("queueAdd",{urls:$("gameURLs").value});
      if(count){$("gameURLs").value="";feedback(t("queueAdded",count));}
    }finally{
      $("enqueue").disabled=false;
      $("enqueue").removeAttribute("aria-busy");
    }
  };
  $("queuePause").onclick=()=>command("queuePause",{paused:!line.paused});
  $("queueList").onclick=async event=>{
    const button=event.target.closest("[data-action]");
    if(!button) return;
    const id=button.closest("[data-id]").dataset.id;
    const action=button.dataset.action;
    if(action==="queueOpen" && job?.id===id) return showPanel("extract");
    if(await command(action,{id}) && action==="queueOpen") showPanel("extract");
  };
  for(const key of ["notifyExtract","notifyStart"]) $(key).onchange=e=>configure({[key]:e.target.checked});
  $("openAccount").onclick=()=>{
    showPanel("settings");
    $("account").open=true;
    $("account").scrollIntoView({block:"start"});
  };
  async function account(type,fields={}){
    accountBusy=true;
    renderConnection();
    $("account").setAttribute("aria-busy","true");
    try {
      const data=await command(type,fields);
      if(data) companion({monitor:data});
    }finally{
      accountBusy=false;
      $("account").removeAttribute("aria-busy");
      renderConnection();
    }
  }
  $("signin").onsubmit=async event=>{
    event.preventDefault();
    const password=$("password").value;
    $("password").value="";
    const email=$("email").value;
    $("email").value="";
    if(!await accountPermission(true))return feedback(t("accountPermission"),true);
    await account("connect",{email,password});
  };
  $("disconnect").onclick=()=>account("disconnect");
  $("device").onchange=e=>account("device",{device:e.target.value});
  const poll=()=>{
    if(!document.hidden && monitor.selected && monitor.transfers.some(t=>!["downloadDone","untracked"].includes(t.state))) command("poll");
  };
  poll();
  setInterval(poll,5000);
}
