import {t,language} from "../core/i18n.js";
import {duration} from "./companion.js";
import {managerIssueKey} from "../core/native.js";
import {fileLabel} from "../core/jdownloader.js";

const $=id=>document.getElementById(id);
const rates=new Map();
let progress=[],current,settings,send,ask;

function button(op,key,item){
  const b=document.createElement("button");
  b.className="mini";
  b.textContent=t(key);
  b.onclick=async()=>{
    if(op==="cancel" && !await ask("managerConfirm","managerCancel")) return;
    b.disabled=true;
    try{await send("native",{operation:op,batch:item.batch});}
    finally{b.disabled=false;}
  };
  return b;
}

function speed(n){
  let i=0;
  while(n>=1024 && i<4){n/=1024;i++;}
  return n.toLocaleString(language,{maximumFractionDigits:1})+" "+["B","KiB","MiB","GiB","TiB"][i];
}

export function transferProblem(item){
  let key=managerIssueKey(item.issueCode);
  const raw=typeof item.issue==="string"?item.issue.trim():"";
  if(key==="managerHost"){
    if(/^HTTP (401|403)\b/.test(raw))key="hostSession";
    else if(/^HTTP (404|410)\b/.test(raw))key="hostUnavailable";
    else if(raw.startsWith("The host sent a web page"))key="hostHTML";
    else if(raw.startsWith("The host sent a different part") || /^HTTP 416\b/.test(raw))key="hostRange";
  }
  const reason=key?t(key):raw && !/(?:https?:\/\/|magnet:\?)/i.test(raw)?raw.slice(0,180):
    item.state==="Failed" || item.failed?t("managerInspect"):"";
  const status=key && (item.issueCode==="Schedule"?raw.match(/\b(?:[01]\d|2[0-3]):[0-5]\d\b/)?.[0]:
    raw.match(/^HTTP [45]\d\d\b/i)?.[0]);
  const provider=["FuckingFast","DataNodes","Fetchio"].includes(item.issueHost)?item.issueHost:"";
  const detail=[reason && provider,status,reason].filter(Boolean).join(" ");
  const index=item.issueIndex;
  const named=detail && item.count>1 && Number.isInteger(index) && index>0 && index<=item.count;
  return [item.failed && item.count>1?t("managerFailedCount",item.failed,item.count):"",
    named?t("managerFileProblem",index,item.count,fileLabel({name:item.issueName}),detail):detail].filter(Boolean).join(" ");
}

function display(item,full){
  const box=document.createElement("div");
  box.className="transfer managed";
  const head=document.createElement("div");
  head.className="line";
  const title=document.createElement("strong");
  title.textContent=full?item.title:"Korvi Manager";
  title.className="transferTitle";
  title.dir="auto";
  const state=document.createElement("span");
  const connecting=item.state==="Downloading" && !item.loaded && !item.speed;
  state.textContent=t("transfer"+(connecting?"Connecting":item.state));
  head.append(title,state);
  const meter=document.createElement("progress");
  meter.max=100;
  const useCount=!item.total && item.count>1;
  const fraction=item.total?Math.min(100,item.loaded*100/item.total):0;
  if(item.total) meter.value=fraction;
  if(useCount){meter.max=item.count;meter.value=item.finished;}
  meter.setAttribute("aria-label",item.title);
  if(useCount)meter.setAttribute("aria-valuetext",t("managerFinished",item.finished,item.count));
  const stats=document.createElement("div");
  stats.className="transferStats line";
  for(const text of [item.total?fraction.toFixed(1)+"%":useCount?item.finished+" / "+item.count:"—",speed(item.loaded)+(item.total?" / "+speed(item.total):""),
      speed(item.speed)+"/s",item.speed && item.total>item.loaded?duration(Math.ceil((item.total-item.loaded)/item.speed)):""]){
    const v=document.createElement("bdi");v.textContent=text;stats.append(v);
  }
  box.append(head,meter,stats);
  const problem=transferProblem(item);
  if(problem){
    const reason=document.createElement("p");
    reason.className="reason";
    reason.textContent=problem;
    box.append(reason);
  }
  const samples=rates.get(item.batch) || [];
  if(samples.length>1 && item.speed){
    const graph=document.createElement("canvas");
    graph.width=660;graph.height=58;
    graph.setAttribute("aria-label",speed(item.speed)+"/s");
    const g=graph.getContext("2d"),max=Math.max(...samples,1);
    g.beginPath();g.strokeStyle=getComputedStyle(document.documentElement).getPropertyValue("--positive");
    g.lineWidth=4;
    samples.forEach((v,i)=>g.lineTo((30-samples.length+i)*660/29,55-52*v/max));
    g.stroke();box.append(graph);
  }
  if(full && item.finished!==item.count && item.state!=="Extracting"){
    const tools=document.createElement("div");tools.className="buttons";
    const paused=item.state==="Paused",failed=["Failed","Cancelled"].includes(item.state);
    if(item.state!=="Review"){
      tools.append(paused?button("resume","managerResume",item):failed?button("retry","managerRetry",item):
        button("pause","managerPause",item));
    }
    if(item.state!=="Cancelled")tools.append(button("cancel","managerCancel",item));
    box.append(tools);
  }
  return box;
}

export function managerView(opts,job,data){
  if(opts) settings=opts;
  if(job!==undefined) current=job;
  if(data){
    progress=data.filter(item=>item.state!=="Cancelled");
    for(const batch of rates.keys())if(!progress.some(item=>item.batch===batch))rates.delete(batch);
    for(const item of progress){
      const history=rates.get(item.batch)||[];
      rates.set(item.batch,[...history,item.speed].slice(-30));
    }
  }
  if(!settings)return;
  $("destination").value=settings.manager?"native":"jd";
  $("managerSetup").hidden=!settings.manager;
  $("account").hidden=settings.manager;
  $("openAccount").hidden=settings.manager;
  $("openManager").hidden=!settings.manager && !progress.length;
  const manager=settings.manager;
  $("send").querySelector("span").textContent=t(manager?"managerSend":"send");
  $("send").title=t(manager?"managerSend":"send");
  $("send").setAttribute("aria-label",$("send").title);
  const active=progress.find(i=>i.batch===current?.nativeBatch);
  if(current?.nativeBatch && current.phase==="sent"){
    $("phase").textContent=t(!active?"unconfirmed":active.state==="Failed"?"transferFailed":"managerSent");
    $("phase").dataset.state=active?.state==="Failed"?"failed":"sent";
    $("detail").textContent=active?"":t("managerChecking");
  }
  $("nativeCurrent").replaceChildren(...(active?[display(active,false)]:[]));
  if(!$("queue").hidden)$("nativeList").replaceChildren(...progress.map(item=>display(item,true)));
  else if(!progress.length)$("nativeList").replaceChildren();
}

export function bindManager(command,configure,confirm){
  send=command;ask=confirm;
  $("destination").onchange=e=>configure({manager:e.target.value==="native"});
  $("openManager").onclick=$("launchManager").onclick=async event=>{
    const b=event.currentTarget;
    b.disabled=true;b.setAttribute("aria-busy","true");
    try{await command("native",{operation:"show"});}
    finally{b.disabled=false;b.removeAttribute("aria-busy");}
  };
  const view=chrome.runtime.connect({name:"manager-view"});
  window.addEventListener("pagehide",()=>view.disconnect(),{once:true});
  chrome.storage.session.get("nativeProgress").then(data=>managerView(null,undefined,data.nativeProgress || []));
}
