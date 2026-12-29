import {bindPacks} from "./packs.js";
import {bindCapture,capturePrompt} from "./capture.js";
import {bindManager,managerView} from "./manager.js";
import {fileHost} from "../core/browser-torrent.js";
import {gameURL,articleURL} from "../core/sources.js";
import {companion,bindCompanion} from "./companion.js";
import {t,language,localize,preference} from "../core/i18n.js";
import {sourceURL,mirrorURL} from "../core/links.js";
import {active,packCodes,chosen,autoTorrents} from "../core/preferences.js";
import {directReady,outputLink,exportText} from "../core/jdownloader.js";
import {dataNodesOnlyReady,requestDataNodesImport} from "../core/datanodes.js";
import {setupUpdates} from "./update.js";
import {label,translate,renderActions,renderFiles,renderHistory,selected,pendingSummary} from "./files.js";

const $=id=>document.getElementById(id);
const system=matchMedia("(prefers-color-scheme: dark)");
let settings,job,recent,pasteEntry,panel="extract",feedbackTimer;

function feedback(message,error=false) {
  clearTimeout(feedbackTimer);
  $("feedback").textContent=message;
  $("feedback").classList.toggle("error",error);
  $("feedback").hidden=false;
  feedbackTimer=setTimeout(()=>{$("feedback").hidden=true;},error ? 6000 : 2500);
}

async function command(type,data={}) {
  try {
    const reply=await chrome.runtime.sendMessage({id:job?.id,type,...data});
    if (!reply.ok) {feedback(translate(reply.detail),true);return;}
    return reply.data ?? true;
  } catch {feedback(t("storageError"),true);}
}

function preferencePage(key) {
  const tab=$(key);
  for(const button of document.querySelectorAll(".prefNav button")){
    const active=button===tab;
    button.setAttribute("aria-pressed",String(active));
    $(button.getAttribute("aria-controls")).hidden=!active;
  }
  $("settings").scrollTop=0;
  if(key!=="transferPrefs")$("password").value="";
}

function showPanel(next) {
  if(next==="settings")preferencePage("transferPrefs");
  const tabs=[...document.querySelectorAll("[data-panel]")];
  const index=name=>tabs.findIndex(tab=>tab.dataset.panel===name);
  const direction=(index(next)-index(panel))*(language==="ar"?-1:1);
  $("password").value="";
  panel=next;
  document.querySelector("nav").style.setProperty("--page",index(next));
  if(direction && !matchMedia("(prefers-reduced-motion: reduce)").matches){
    $(next).animate([{opacity:.4,transform:"translateX("+Math.sign(direction)*12+"px)"},
      {opacity:1,transform:"none"}],{duration:190,easing:"cubic-bezier(.2,.75,.2,1)"});
  }
  for(const button of document.querySelectorAll("[data-panel]")){
    const show=button.dataset.panel===next;
    if(show) button.setAttribute("aria-current","page");
    else button.removeAttribute("aria-current");
    $(button.dataset.panel).hidden=!show;
  }
  if(next==="history") renderHistory(recent,job,language);
  if(next==="queue") managerView(settings,job);
}

function theme() {
  const dark=settings.theme==="dark" || settings.theme==="system" && system.matches;
  document.documentElement.toggleAttribute("data-dark",dark);
  $("toggleTheme").querySelector("use").setAttribute("href",dark ? "#sun" : "#moon");
}

function quickAuto(){
  $("quick").hidden=/^\s*https:\/\/datanodes\.to\//i.test($("address").value);
  let torrent=false;
  try{torrent=settings.manager && articleURL(sourceURL($("address").value));}catch{}
  const input=$("autoSend"),key=torrent?"autoTorrents":"autoSend";
  input.dataset.pref=torrent?"autoTorrents":"auto";
  input.checked=torrent?autoTorrents(settings):settings.auto;
  input.previousElementSibling.dataset.i18n=key;
  input.previousElementSibling.textContent=t(key);
}

function settingsView() {
  theme();
  $("theme").value=settings.theme;
  $("auto").checked=settings.auto;
  $("torrentSetting").hidden=!settings.manager;
  $("autoTorrents").checked=autoTorrents(settings);
  quickAuto();
  $("extras").checked=settings.extras;
  $("fallbackAuto").checked=settings.mirrors;
  $("keepHistory").checked=settings.history;
  const names=new Intl.DisplayNames([language],{type:"language"});
  const list=settings.packs.map(code=>names.of(code)).join(", ") || t("allPacks");
  $("packSummary").textContent=list;
  $("quickText").textContent=list+" · "+t(settings.extras?"extrasOn":"extrasOff");
  $("selection").title=$("quickText").textContent;
  for(const input of $("languages").querySelectorAll("input")) input.checked=settings.packs.includes(input.value);
}

function languageOptions() {
  const names=new Intl.DisplayNames([language],{type:"language"});
  $("languages").replaceChildren(...packCodes.map(code=>{
    const label=document.createElement("label");
    const input=document.createElement("input");
    input.type="checkbox";
    input.value=code;
    label.append(input,names.of(code));
    return label;
  }));
}

async function configure(patch) {
  settings={...settings,...patch};
  if(patch.language){localize(patch.language);languageOptions();}
  settingsView();
  render();
  await command("prefs",{patch});
}

function hasFocusJob() {
  return active(job?.phase);
}

function render() {
  const busy=hasFocusJob();
  $("source").hidden=!!job;
  $("results").hidden=!job;
  $("actions").hidden=true;
  $("updateCheck").disabled=busy;
  $("recover").hidden=!job?.items.length || busy;
  $("overrides").hidden=busy || job?.phase==="choosing" || (job && !job.items.some(i=>i.checked && !directReady(i)));
  $("clear").hidden=!$("address").value;
  if(panel==="history") renderHistory(recent,job,language);
  if($("jdDialog").open && job?.phase!=="jdWait") $("jdDialog").close();
  companion({settings,job});
  managerView(settings,job);
  if(!job) return;
  const choosing=job.phase==="choosing";
  $("progress").hidden=$("count").parentElement.hidden=choosing;
  const watching=job.watchDN?.expires>Date.now();
  if(job.dnList || watching && job.watchDN.only)$("mode").value="dnOnly";
  const list=chosen(job);
  const only=$("mode").value==="dnOnly" && settings.manager && !job.submitted && !job.restored && !job.review;
  if(only || job.dnList)$("overrides").hidden=true;
  const ready=list.filter(only?dataNodesOnlyReady:directReady);
  const pending=list.length-ready.length;
  const phase=$("phase");
  phase.dataset.state=job.phase;
  phase.textContent=label(job.phase,job.nativeBatch);
  $("game").title=job.title;
  $("fresh").hidden=busy;
  $("stop").hidden=(!busy && !watching) || job.phase==="sending";
  const found=(job.reviewLinks || []).filter(link=>link.host).length;
  $("count").textContent=job.attachmentName || (!job.items.length && job.reviewLinks?.length ?
    (found?t("hostCount",found):busy?t("findingSource"):t("hostCount",0)):t("count",ready.length,list.length));
  $("progress").setAttribute("role","progressbar");
  $("progress").setAttribute("aria-label",t("meter"));
  const percent=job.attachmentName?100:list.length ? Math.round(ready.length*100/list.length) : 0;
  $("progress").setAttribute("aria-valuenow",percent);
  $("segment").style.width=percent+"%";
  $("segment").classList.toggle("done",!!list.length && !pending);
  const groups=[];
  for(const [key,name] of [[undefined,"FF"],["filekeeper","FileKeeper"],["datanodes","DataNodes"]]){
    const n=ready.filter(i=>!i.external && i.provider===key).length;
    if(n) groups.push(name+" "+n);
  }
  if(ready.some(i=>i.external)) groups.push(new URL(job.url).hostname);
  $("mirrors").textContent=groups.join(" · ");
  $("detail").textContent=only && watching ? t(["dnCheck","dnLane","dnReceipt"][job.watchDN.step] || "dnCheck",job.items[job.watchDN.index].name) :
    choosing ? t("pickHint") : job.phase==="sent" ? (job.nativeBatch?"":t("sent",job.sendCount)) :
    job.phase==="sending" ? t(job.settings.manager?"managerSending":"sending") :
    job.phase==="complete" && settings.manager && !job.submitted && ready.length && !pending ? t("managerReady") :
    translate(job.detail) || (busy?t("bgHint"):"");
  const warnings=job.warnings.map(translate);
  if (job.noLanguage) warnings.push(t("noLanguage"));
  if (job.problem) warnings.push(translate(job.problem));
  if (job.mirrorProblem) warnings.push(translate(job.mirrorProblem));
  if (job.phase==="jdUnknown" && !job.problem) warnings.push(t("jdUnknown"));
  if(!only && !watching && !choosing && !busy && pending && !job.attachmentName && job.phase!=="sent" && job.problem?.key!=="firstMissing"){
    warnings.push(pendingSummary(list,job.deferredReason));
  }
  $("warning").textContent=warnings.join(" ");
  $("issues").hidden=choosing || busy || !pending || !!job.attachmentName;
  const blocked=list.find(i=>!i.direct && i.state==="blocked");
  $("verify").hidden=only || !!job.attachmentName || busy || (job.items.length>0 && !blocked);
  $("verify").querySelector("span").textContent=blocked ? t("open","FuckingFast") : t("sourcePage");
  $("verify").setAttribute("aria-label",$("verify").textContent);
  $("retry").hidden=only || watching || choosing || !!job.attachmentName || busy || (!!job.items.length && !pending);
  $("retry").querySelector("span").textContent=t(job.phase==="paused"?"resume":"retry");
  $("fitGirlTorrent").hidden=only || choosing || busy || !settings.manager || !job.fitGirlTorrent || job.submitted || !pending;
  $("refresh").hidden=job.dnList || only || choosing || busy || !job.items.length;
  $("alerts").hidden=!!(!warnings.length && $("verify").hidden && $("retry").hidden && $("refresh").hidden);
  $("fileTools").hidden=!job.items.length;
  renderActions(job,list,pending,busy,settings.manager);
  renderFiles(job,language,settings.manager);
  managerView(settings,job);
  const hostLinks=job.attachmentName?[]:[...(job.reviewLinks || [])].sort((a,b)=>Number(!!b.fileName)-Number(!!a.fileName));
  $("reviewLinks").replaceChildren(...hostLinks.map(item=>{
    const a=document.createElement("a");
    const label=item.host ? item.host+(item.kind==="Torrent"?" · Torrent":"") : new URL(item.url).hostname;
    a.textContent=[label,item.fileName,item.restricted?t("hostVerify"):t(item.host?"hostOpen":"reviewName")]
      .filter(Boolean).join(" · ");
    a.title=item.url;
    a.href=item.url;a.target="_blank";a.rel="noreferrer noopener";
    if(!busy && job.phase==="partialJob" && autoTorrents(settings) && autoTorrents(job.settings) &&
       job.settings.manager && !job.items.length && !job.submitted && !job.review && !job.restored && fileHost(item)){
      a.textContent+=" · "+t("collectTorrent");
      const id=job.id;
      a.onclick=async event=>{
        event.preventDefault();
        const watch=await chrome.permissions.request({permissions:["downloads"]}).catch(()=>false);
        await command("openTorrent",{id,url:item.url,watch});
      };
    }
    return a;
  }));
  if(job.phase==="jdWait"){
    $("jdPending").textContent=t("jdPending",job.sendCount);
    if(!$("jdDialog").open) $("jdDialog").showModal();
  }
}

function showCurrent(value) {
  if(value) pasteEntry=null;
  if (value?.id!==job?.id || value && value.time!==job?.time) {
    $("extract").scrollTop=0;
    $("rows").replaceChildren();
    $("kind").value=$("searchFile").value="";
    $("mode").value="direct";
    $("backup").value=value?.mirrors.filekeeper || "";
    $("dataPaste").value=value?.mirrors.datanodes || "";
    $("overrides").open=false;
  }
  job=value;
  render();
}

function ask(message,action) {
  const dialog=$("confirm");
  $("confirmMessage").textContent=t(message);
  $("proceed").textContent=t(action);
  return new Promise(resolve=>{
    dialog.onclose=()=>resolve(dialog.returnValue==="yes");
    $("proceed").title=t(action);
    $("proceed").setAttribute("aria-label",t(action));
    $("proceed").onclick=()=>dialog.close("yes");
    $("cancelDialog").onclick=()=>dialog.close("no");
    dialog.returnValue="";
    dialog.showModal();
  });
}

function mirrors(){
  return {filekeeper:$("backup").value,datanodes:$("dataPaste").value};
}

async function submit(){
  try {
    const raw=$("address").value;
    if(/^\s*https:\/\/datanodes\.to\//i.test(raw))return await command("dnList",{urls:raw});
    if(raw.length>2048)throw new Error(t("badUrl"));
    const url=sourceURL($("address").value);
    $("submit").disabled=true;
    $("submit").setAttribute("aria-busy","true");
    const resume=pasteEntry && url.href.split("#")[0]===pasteEntry.url;
    if(pasteEntry && !resume) {feedback(t("pasteAgain"),true);return;}
    await command(resume?"restore":"start",{id:pasteEntry?.id,url:url.href,mirrors:mirrors()});
  } catch(error) {feedback(error.message,true);}
  finally {$("submit").disabled=false;$("submit").removeAttribute("aria-busy");}
}

async function copy(text) {
  try {
    await navigator.clipboard.writeText(text);
    feedback(t("copied",text.split("\r\n").length));
  } catch {
    const field=$("manual").querySelector("textarea");
    field.value=text;
    $("manual").showModal();
    field.select();
  }
}

async function transfer(action) {
  const mode=$("mode").value;
  try {
    if(action==="send"){
      const {id,submitted}=job;
      if(mode==="dnOnly"){
        const indices=job.items.flatMap((item,index)=>item.checked?[index]:[]);
        if(indices.some(i=>!dataNodesOnlyReady(job.items[i])) &&
           !await chrome.permissions.request({permissions:["downloads"]}).catch(()=>false))
          return feedback(t("denied"),true);
        return command("send",{id,mode,indices});
      }
      if(submitted && !await ask("tried","resend")) return;
      return command("send",{id,mode,confirmed:submitted});
    }
    const text=exportText(selected(job.items,mode),mode);
    if(action==="copy") return copy(text);
    const link=document.createElement("a");
    link.href=URL.createObjectURL(new Blob([text+"\r\n"],{type:"text/plain;charset=utf-8"}));
    link.download=(job.title.replace(/[^\p{L}\p{N}._ -]/gu,"").slice(0,60).trim() || "Korvi")+"-"+mode+".txt";
    link.click();
    setTimeout(()=>URL.revokeObjectURL(link.href),30000);
  } catch(error) {feedback(error.message,true);}
}

function bindControls() {
  for(const button of document.querySelectorAll(".prefNav button")){
    button.onclick=()=>preferencePage(button.id);
  }
  for(const button of document.querySelectorAll("[data-panel]")){
    button.onclick=()=>showPanel(button.dataset.panel);
  }
  $("help").onclick=()=>$("guide").showModal();
  $("selection").onclick=()=>{
    showPanel("settings");
    $("packs").open=true;
    $("packs").scrollIntoView({block:"start"});
  };
  $("toggleTheme").onclick=()=>configure({theme:document.documentElement.hasAttribute("data-dark")?"light":"dark"});
  system.onchange=theme;
  for(const key of ["theme","language"]) $(key).onchange=event=>configure({[key]:event.target.value});
  for(const [id,key] of Object.entries({extras:"extras",fallbackAuto:"mirrors",auto:"auto",autoTorrents:"autoTorrents",autoSend:"auto",keepHistory:"history"})){
    $(id).onchange=async event=>{
      const value=event.target.checked;
      if(key==="history" && !value && recent.length && !await ask("forgetHistory","clearAll")){
        settingsView();
        return;
      }
      configure({[event.target.dataset.pref || key]:value});
    };
  }
  const browserLanguage=navigator.languages.map(tag=>tag.toLowerCase().split("-")[0])
    .find(code=>packCodes.includes(code));
  $("useBrowser").hidden=!browserLanguage;
  $("useBrowser").onclick=()=>configure({packs:[browserLanguage]});
  $("allLanguages").onclick=()=>configure({packs:[]});
  $("languages").onchange=()=>configure({packs:[...$("languages").querySelectorAll(":checked")].map(i=>i.value)});

  $("source").onsubmit=event=>{event.preventDefault();submit();};
  const input=$("address");
  input.onpaste=event=>{
    const raw=event.clipboardData?.getData("text/plain")?.trim();
    if(!/^https:\/\/datanodes\.to\//i.test(raw))return;
    event.preventDefault();
    if(raw.length>input.maxLength){feedback(t("dnListFormat"),true);return;}
    input.value=raw.replace(/\s+/g," ");
    input.dispatchEvent(new Event("input"));
  };
  input.oninput=event=>{
    quickAuto();
    $("clear").hidden=!input.value;
    $("addressLabel").dataset.i18n="sourceLabel";
    if(!input.value) pasteEntry=null;
    $("addressLabel").textContent=t("sourceLabel");
    if(event.inputType==="insertFromPaste"){
      try {if(gameURL(sourceURL(input.value))) submit();} catch { /* Allow edits. */ }
    }
  };
  $("clear").onclick=()=>{pasteEntry=null;input.value="";input.dispatchEvent(new Event("input"));input.focus();};
  $("fresh").onclick=async()=>{
    if(await command("reset")) {
      showCurrent(null);
      $("clear").click();
    }
  };
  $("fitGirlTorrent").onclick=async()=>{
    const id=job.id;
    if(await ask("fitGirlConfirm","fitGirlTorrent"))await command("fitGirlTorrent",{id,confirmed:true});
  };
  bindPacks(command,render);
  $("prepareLinks").onclick=()=>command("retry",{mirrors:mirrors()});
  $("issues").onclick=()=>{
    $("fileDisclosure").setAttribute("aria-expanded","true");
    $("searchFile").value="";
    $("kind").value="todo";
    renderFiles(job,language,settings.manager);
    $("fileTools").scrollIntoView({block:"start"});
    $("kind").focus({preventScroll:true});
  };
  $("refresh").onclick=()=>command("refresh");
  $("verify").onclick=()=>command("verify");
  $("retry").onclick=()=>command("retry",{mirrors:mirrors()});
  $("recover").onclick=()=>command("backup",{mirrors:mirrors()});
  $("stop").onclick=$("jdCancel").onclick=()=>command("stop");
  $("jdDialog").oncancel=event=>{event.preventDefault();command("stop");};
  $("jdRetry").onclick=()=>command("retryJD");
  $("searchFile").oninput=$("kind").onchange=$("mode").onchange=render;
  $("all").onchange=event=>{
    const indices=[...$("rows").children].filter(row=>!row.hidden).map(row=>Number(row.dataset.index));
    command("select",{indices,value:event.target.checked});
  };
  $("rows").onchange=event=>{
    if(!event.target.matches(".pick")) return;
    const index=Number(event.target.closest("[data-index]").dataset.index);
    command("select",{indices:[index],value:event.target.checked});
  };
  $("rows").onclick=async event=>{
    const target=event.target.closest("button,a");
    if(!target) return;
    const index=Number(target.closest("[data-index]").dataset.index);
    const item=job.items[index];
    if(target.matches(".one")) return command("retry",{index,mirrors:mirrors()});
    if(target.matches(".copyOne")) return copy(outputLink(item,$("mode").value));
    if(target.matches("a") && item.checked && !item.direct && target.href===mirrorURL(item,"datanodes")){
      event.preventDefault();
      const id=job.id;
      // Request optional access in the actual click, before the popup closes.
      // A denial still opens the ordinary host page for manual import.
      const watch=target.matches(".dn") && settings.manager && !job.submitted && !job.restored &&
        await chrome.permissions.request({permissions:["downloads"]}).catch(()=>false);
      return command("opened",{id,index,watch});
    }
    if(target.matches(".importDN")) {
      const id=job.id;
      try {await command("import",{id,index,started:await requestDataNodesImport(item)});}
      catch(error){feedback(t(error.code==="denied"?"denied":"dnVerify"),true);}
    }
  };
  for(const [id,action] of [["copyAll","copy"],["save","save"],["send","send"]]){
    $(id).onclick=()=>transfer(action);
  }
  $("recent").onclick=async event=>{
    const target=event.target.closest("button");
    if(!target) return;
    const id=target.closest("[data-id]").dataset.id;
    if(target.matches(".remove")) return command("remove",{id});
    const entry=recent.find(item=>item.id===id);
    if(!entry) return;
    if(new URL(entry.url).hostname==="paste.fitgirl-repacks.site" && job?.id!==id){
      if(!await command("reset")) return;
      showCurrent(null);
      showPanel("extract");
      $("clear").click();
      pasteEntry=entry;
      input.value=entry.url+"#";
      $("clear").hidden=false;
      input.select();
      feedback(t("pasteAgain"));
    } else if(await command("restore",{id})) showPanel("extract");
  };
  $("clearHistory").onclick=async()=>{
    if(await ask("clearHistory","clearAll")) command("remove",{id:null});
  };
}

async function init(){
  localize();
  setupUpdates();
  const token=new URLSearchParams(location.search).get("capture");
  if(token!==null || location.search==="?update"){
    document.querySelector("main").hidden=document.querySelector("nav").hidden=true;
    $("toggleTheme").hidden=$("help").hidden=true;
    settings=(await chrome.storage.local.get("settings")).settings || {theme:"system"};
    localize(settings.language);
    theme();
    if(token!==null)return capturePrompt(token);
    $("updateDialog").onclose=()=>window.close();
    $("updateCheck").click();
    return;
  }
  const data=await command("init",{legacy:{language,auto:preference("autoSend")==="true"}});
  if(!data) return;
  settings=data.settings;
  recent=data.history;
  localize(settings.language);
  languageOptions();
  settingsView();
  showPanel(panel);
  showCurrent(data.job);
  companion(data);
  bindControls();
  bindCompanion(command,configure,showPanel,feedback);
  bindManager(command,configure,ask);
  void bindCapture(feedback).catch(()=>feedback(t("storageError"),true));
  chrome.storage.onChanged.addListener((changes,area)=>{
    if(area==="session" && changes.current) showCurrent(changes.current.newValue || null);
    if(area==="session" && changes.nativeProgress) managerView(null,undefined,changes.nativeProgress.newValue);
    if(area==="session" && changes.monitor) companion({monitor:changes.monitor.newValue});
    if(area!=="local") return;
    if(changes.line) companion({line:changes.line.newValue});
    if(changes.recent) {
      recent=changes.recent.newValue || [];
      if(panel==="history") renderHistory(recent,job,language);
    }
    if(changes.settings?.newValue){
      settings=changes.settings.newValue;
      if(language!==settings.language){localize(settings.language);languageOptions();}
      settingsView();
      render();
    }
  });
  // Pick up any checkpoint written while the popup was being initialized.
  const snapshot=await chrome.storage.session.get("current");
  if(snapshot.current!==undefined) showCurrent(snapshot.current);
  if(!job){
    const [tab]=await chrome.tabs.query({active:true,currentWindow:true});
    try {
      const url=sourceURL(tab.url);
      if(job || $("address").value) return;
      $("address").value=url.href;
      quickAuto();
      $("clear").hidden=false;
      if(gameURL(url)){
        $("addressLabel").dataset.i18n="currentGame";
        $("addressLabel").textContent=t("currentGame");
      }
    } catch { /* A supported game page is optional. */ }
  }
}
init().catch(error=>{console.error(error);feedback(t("storageError"),true);});
