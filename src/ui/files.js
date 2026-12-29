import {t} from "../core/i18n.js";
import {mirrorURL} from "../core/links.js";
import {dataNodesOnlyReady,eligibleVolume} from "../core/datanodes.js";
import {directReady,fileLabel,outputLink} from "../core/jdownloader.js";
import {active} from "../core/preferences.js";
import {renderPacks} from "./packs.js";

const $=id=>document.getElementById(id);
export const translate=x=>x?.key ? t(x.key,...(x.args || []).map(translate)) : String(x ?? "");
export const label=(phase,native=false)=>native && phase==="sent"?t("managerSent"):t(({sent:"sentTitle",recovering:"recoveryTitle",failed:"jobFailed",
  jdWait:"jdTitle",jdUnknown:"unconfirmed"})[phase] || phase);

const provider={filekeeper:"FileKeeper",datanodes:"DataNodes"};
const missing=["missing","blocked","failed","network","redirect","limited"];
export const selected=(items,mode)=>items.filter(i=>i.checked && (mode!=="readyOnly" || directReady(i)));

// A host pause can leave dozens of unvisited rows. Surface the cause before
// the list, separately from files the host actually reported as missing.
export function pendingSummary(items,deferredReason){
  const missing=items.filter(i=>i.checked && !directReady(i));
  if(!missing.length)return "";
  const waiting=missing.filter(i=>i.state==="waiting").length;
  const stop=missing.find(i=>i.state==="blocked" || i.state==="limited")?.state ||
    (waiting && deferredReason);
  const first=missing[0];
  const cause=stop==="blocked"?t("ffVerify"):stop==="limited"?t("ffLimited"):
    stop || first.state==="network"?t("ffInterrupted"):
    first.dnIssue?t(first.dnIssue):first.mirrorIssue?translate(first.mirrorIssue):
    first.state==="missing"?t("ffDeleted"):t("ffPending");
  return [t("firstMissing",missing.length,translate(fileLabel(first))),
    waiting?t("ffUntried",waiting):"",cause].filter(Boolean).join(" ");
}

function shorten(name) {
  return name.length>39 ? name.slice(0,17)+"…"+name.slice(-20) : name;
}

function refreshRow(row,item,mode,busy,assist,watching) {
  const q=selector=>row.querySelector(selector);
  const out=outputLink(item,mode);
  const only=mode==="dnOnly";
  const ready=only?dataNodesOnlyReady(item):directReady(item);
  const state=ready?"ready":only?(watching?"loading":"mirror"):item.state==="ready"?"failed":item.state;
  const failed=!ready && (missing.includes(state) || !!item.dnIssue || !!item.mirrorError);
  row.dataset.tone=!item.checked ? "" : ready ? "ok" : failed ? "error" : ["loading","recovering","retrying"].includes(state) ? "busy" : "";
  q(".state").textContent=t(item.checked ? state : "skipped");
  q(".host").textContent=only?"DataNodes":item.external?(item.catalogBytes?"Magnet · Torrents CSV":item.torrent?"BitTorrent":new URL(item.page).hostname):(provider[item.provider || item.onlyMirror] || "FuckingFast")+(item.status ? " · HTTP "+item.status : "");
  q(".pick").checked=item.checked;
  q(".pick").disabled=busy;
  q(".pick").setAttribute("aria-label",t("selectFile",item.name));
  const file=q(".file");
  file.textContent=shorten(item.name);
  const href=out || (only?"":item.page);
  file.title=item.name+"\n"+href;
  if(item.torrent || !href || watching) file.removeAttribute("href");
  else file.href=href;
  q(".copyOne").disabled=!out;
  q(".copyOne").title=out ? t("copy") : t("unavailable");
  q(".fix").hidden=only || busy || ready || !item.checked;
  if(!q(".fix").hidden) {
    const fk=mirrorURL(item,"filekeeper"),dn=mirrorURL(item,"datanodes");
    q(".fk").hidden=!fk;
    q(".dn").hidden=!dn;
    if(fk) q(".fk").href=fk;
    if(dn){
      q(".dn").href=dn;
      q(".dn").textContent=assist?t("takeDN"):"DataNodes";
      q(".dn").title=assist?t("watchDN"):t("open","DataNodes");
    }
    q(".importDN").hidden=!item.dnStarted;
    q(".reason").textContent=[translate(item.mirrorIssue),watching?t("watchDN"):item.dnStarted?t("finishDN"):
      item.dnIssue?t(item.dnIssue):state==="blocked"?t("ffVerify"):state==="limited"?t("ffLimited"):""].filter(Boolean).join(" ");
  }
}

export function renderFiles(job,lang,manager) {
  const busy=active(job.phase);
  const assist=manager && !job.restored && !job.submitted;
  const mode=$("mode").value;
  const rows=$("rows");
  const show=renderPacks(job,lang,busy);
  rows.hidden=$("fileTools").hidden=!show;
  if(!show){
    $("empty").hidden=true;
    return;
  }
  if(rows.dataset.id!==job.id || rows.childElementCount!==job.items.length){
    rows.dataset.id=job.id;
    const fragment=document.createDocumentFragment();
    job.items.forEach((_,i)=>{
      const row=$("row").content.firstElementChild.cloneNode(true);
      row.dataset.index=i;
      fragment.append(row);
    });
    rows.replaceChildren(fragment);
  }
  const kind=$("kind").value,search=$("searchFile").value.trim().toLowerCase();
  let visible=0, checked=0;
  job.items.forEach((item,i)=>{
    const row=rows.children[i];
    const matches=!kind || item.type===kind || (kind==="ready" && directReady(item)) || (kind==="todo" && item.checked && !directReady(item));
    row.hidden=!(matches && item.name.toLowerCase().includes(search));
    if(row.hidden) return;
    visible++;
    if(item.checked) checked++;
    const watching=job.watchDN?.index===i && job.watchDN.expires>Date.now();
    const key=[lang,mode,assist,watching,item.name,item.page,item.checked,item.state,item.direct,item.status,item.provider,item.mirrorError,item.dnIssue,item.dnStarted,
      item.mirrors?.filekeeper,item.mirrors?.datanodes,busy].join("|");
    if(row.lastKey===key) return;
    refreshRow(row,item,mode,busy,assist,watching);
    row.lastKey=key;
  });
  $("all").disabled=busy || !visible;
  $("all").checked=visible>0 && checked===visible;
  $("all").indeterminate=checked>0 && checked<visible;
  $("empty").hidden=!!visible || !job.items.length;
}

export function renderActions(job,list,pending,busy,manager) {
  $("actions").hidden=!job.items.length || busy;
  $("chosen").textContent=t("chosen",list.length,job.items.length);
  const mode=$("mode");
  const watching=job.watchDN?.expires>Date.now();
  const eligible=manager && !job.submitted && !job.restored && !job.review;
  const allowDN=eligible && list.length>0 && list.every(eligibleVolume);
  const keepDN=eligible && mode.value==="dnOnly";
  const choosing=job.phase==="choosing";
  mode.hidden=choosing && !allowDN && !keepDN;
  mode.disabled=watching || !!job.dnList;
  for(const choice of mode.options){
    const key=choice.value;
    if(key==="dnOnly") choice.hidden=!job.dnList && !allowDN && !keepDN;
    if(key==="page") choice.hidden=choosing;
    if(key==="readyOnly") choice.hidden=!pending || pending===list.length;
    if(provider[key]) choice.hidden=choosing || !pending || !list.every(i=>outputLink(i,key));
  }
  if(mode.selectedOptions[0]?.hidden) mode.value="direct";
  const value=mode.value;
  const unavailable=manager && !["readyOnly","direct","dnOnly"].includes(value);
  const unsupported=!manager && list.some(i=>i.torrent);
  const available=list.length-pending;
  $("modeHint").textContent=!list.length ? t("choose") :
    job.dnList && !manager ? t("dnManager") :
    job.submitted ? t("tried") :
    value==="dnOnly" ? allowDN?t("dnSequence",list.length):t("dnMismatch") :
    unavailable ? t("nativeDirect") : unsupported ? t("torrentOnly") :
    value==="page" ? t("pagesHint") :
    value==="readyOnly" ? t("partial",available,list.length) :
    provider[value] ? t("mixed",available,pending,provider[value]) :
    job.phase==="choosing" ? "" :
    pending && manager && available ? t("managerPartial",available) : pending ? t("pending",pending) : "";
  for(const id of ["copyAll","save","send"]) $(id).disabled=busy || !list.length || !!(pending && value==="direct");
  const preparing=job.phase==="choosing" && value==="direct";
  $("copyAll").hidden=$("save").hidden=preparing || value==="dnOnly";
  $("prepareLinks").hidden=!preparing;
  $("prepareLinks").disabled=busy || !list.length;
  if(preparing)$("send").disabled=busy || !list.length;
  if(unavailable || unsupported || watching || (value==="dnOnly" && !allowDN)) $("send").disabled=true;
}

export function renderHistory(recent,current,lang) {
  $("none").hidden=!!recent.length;
  $("clearHistory").hidden=!recent.length;
  const fragment=document.createDocumentFragment();
  for(const record of recent){
    const row=document.createElement("div");
    row.className="history-row";
    row.dataset.id=record.id;
    const info=document.createElement("div");
    info.className="info";
    const title=document.createElement("strong");
    title.dir="auto";
    title.textContent=title.title=record.title;
    const meta=document.createElement("div");
    meta.className="date";
    const date=new Date(record.time).toLocaleDateString(lang,{day:"numeric",month:"short"});
    meta.textContent=[date,active(record.phase)&&record.id!==current?.id?t("paused"):label(record.phase,record.native),record.ready+"/"+record.total].join(" · ");
    info.append(title,meta);
    const restore=document.createElement("button");
    restore.className="mini restore";
    restore.disabled=active(current?.phase);
    restore.textContent=t("restore");
    const remove=document.createElement("button");
    remove.className="icon remove";
    remove.setAttribute("aria-label",t("remove")+" "+record.title);
    remove.append($("clear").querySelector("svg").cloneNode(true));
    row.append(info,restore,remove);
    fragment.append(row);
  }
  $("recent").replaceChildren(fragment);
}
