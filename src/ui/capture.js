import {pageAccess} from "../core/page-media.js";
import {captureAccess,captureSettings,releasableOrigins,inspectTab,mediaChoices,publicSource,ruleHost,siteOrigins,validName} from "../core/capture.js";
import {watchingYouTube,youtubeId} from "../core/youtube.js";
import {t} from "../core/i18n.js";
import {translate} from "./files.js";

const $=id=>document.getElementById(id);
const actionLabel=action=>action==="korvi"?"Korvi":
  t(action==="ask"?"captureAsk":action==="default"?"captureDefault":"captureBrowser");
const outcome=state=>t(state==="committed"?"managerSent":state==="review"?"captureReview":
  state==="uncertain"?"captureWarning":"captureFallback");

async function request(message){
  const reply=await chrome.runtime.sendMessage(message).catch(()=>null);
  if(!reply?.ok)throw new Error(translate(reply?.detail) || t("captureGone"));
  return reply.data;
}

export async function capturePrompt(token){
  $("capturePrompt").hidden=false;
  const status=$("captureStatus"),field=$("captureName"),send=$("captureSend"),keep=$("captureKeep");
  keep.onclick=()=>window.close();
  const done=text=>{
    send.hidden=true;
    keep.disabled=false;
    keep.textContent=t("close");
    field.readOnly=true;
    status.textContent=text;
  };
  $("captureNameLine").hidden=true;
  try{
    const info=await request({type:"captureInfo",token});
    const playlist=["hls","dash"].includes(info.media);
    const detail=playlist?info.media.toUpperCase():info.total?(info.total/1048576).toFixed(1)+" MiB":"";
    $("captureHost").textContent=[info.host,detail].filter(Boolean).join(" · ");
    $("captureNameLine").hidden=playlist;
    field.value=info.name || "";
    field.readOnly=!info.manual;
    const prompt=t(info.manual?"captureManualHint":"captureAskHint");
    status.textContent=prompt;
    field.oninput=()=>{status.textContent=prompt;};
    if(!info.manual)keep.textContent=t("captureKeep");
    send.hidden=false;
    const timer=setTimeout(()=>done(t("captureGone")),Math.max(0,info.until-Date.now()));
    send.onclick=async()=>{
      const name=field.value.trim();
      if(name && !validName(name)){
        field.focus();
        status.textContent=t("managerFileName");
        return;
      }
      clearTimeout(timer);
      send.disabled=keep.disabled=field.readOnly=true;
      status.textContent=t("managerSending");
      try{done(outcome(await request({type:"captureAccept",token,name})));}
      catch(error){done(error.message);}
    };
  }catch(error){done(error.message);}
}

async function scan(){
  const dialog=$("mediaDialog"),hint=$("mediaHint"),list=$("mediaChoices");
  list.replaceChildren();
  hint.textContent="";
  dialog.showModal();
  try{
    const [tab]=await chrome.tabs.query({active:true,currentWindow:true});
    if(!publicSource(tab?.url) || tab.incognito!==false)throw new Error();
    const [result]=await chrome.scripting.executeScript({target:{tabId:tab.id},func:inspectTab});
    const links=mediaChoices(result?.result?.items);
    hint.textContent=t(links.length?"captureMediaHint":result?.result?.protectedMedia?"captureProtected":"captureNoMedia");
    for(const {source,name,media,size} of links){
      const button=document.createElement("button");
      const primary=document.createElement("b"),detail=document.createElement("small");
      const host=new URL(source).hostname;
      primary.textContent=name || host;
      primary.dir="auto";
      detail.textContent=[media.toUpperCase(),size,name?host:""].filter(Boolean).join(" · ");
      detail.dir="ltr";
      button.append(primary,detail);
      button.onclick=async()=>{
        const buttons=[...list.children].filter(b=>!b.disabled);
        for(const b of buttons)b.disabled=true;
        hint.textContent=t("managerSending");
        try{
          hint.textContent=outcome(await request({type:"captureMedia",source,media}));
          button.dataset.sent="true";
        }catch(error){hint.textContent=error.message;}
        finally{for(const b of buttons)b.disabled=b.dataset.sent==="true";}
      };
      list.append(button);
    }
  }catch{hint.textContent=t("capturePrivate");}
}

// Lifetime is exactly that of the action popup. No content script, broad
// host grant or background history is needed to follow the current player.
function bindYouTube(){
  const card=$("youtubeCard"),title=$("youtubeTitle"),hint=$("youtubeStatus");
  const buttons={mp4:$("youtubeMp4"),mp3:$("youtubeMp3")};
  let enabled=false,current,revision=0,timer,busy;
  const added=new Set();
  function message(key,error=false){
    hint.dataset.i18n=key;
    hint.textContent=t(key);
    hint.classList.toggle("error",error);
  }
  function controls(){
    for(const [format,button] of Object.entries(buttons)){
      button.disabled=!!busy || added.has(format);
      button.setAttribute("aria-busy",String(busy===format));
    }
  }
  async function refresh(attempt=0){
    clearTimeout(timer);
    const ticket=++revision;
    const next=enabled?await watchingYouTube(chrome).catch(()=>null):null;
    if(ticket!==revision)return;
    const changed=next?.id!==current?.id || next?.tabId!==current?.tabId;
    if(changed){added.clear();busy=null;}
    const reset=changed || next?.issue!==current?.issue;
    current=next;
    card.hidden=!next;
    title.textContent=next?.title || "";
    if(!next)return;
    title.hidden=$("youtubeChoices").hidden=!!next.issue;
    $("youtubeRetry").hidden=!next.issue;
    const n=next.duration;
    $("youtubeDuration").textContent=n?[...(n>=3600?[Math.floor(n/3600)]:[]),Math.floor(n/60)%60,n%60]
      .map((v,i)=>i?String(v).padStart(2,"0"):String(v)).join(":"):"";
    if(reset)message(next.issue || "youtubeHint");
    controls();
    // Allow for the short interval between a URL change and player metadata.
    if(next.issue==="youtubeWaiting" && attempt<5)timer=setTimeout(()=>refresh(attempt+1),400*(attempt+1));
  }
  for(const [format,button] of Object.entries(buttons)){
    button.onclick=async()=>{
      if(!current || current.issue || busy || added.has(format))return;
      const {id,tabId}=current;
      const active=()=>current?.id===id && current.tabId===tabId;
      busy=format;
      controls();
      message("managerSending");
      try{
        const state=await request({type:"captureYouTube",id,tabId,format});
        if(!active())return;
        if(state==="committed")added.add(format);
        message(state==="committed"?"managerSent":"youtubeSetup");
      }catch(error){
        if(!active())return;
        delete hint.dataset.i18n;
        hint.textContent=error.message;
        hint.classList.add("error");
        await refresh();
      }finally{
        if(active()){busy=null;controls();}
      }
    };
  }
  $("youtubeRetry").onclick=()=>refresh();
  chrome.tabs.onUpdated?.addListener((id,change,tab)=>{
    if(!enabled || !tab.active || (!change.url && !change.title && change.status!=="complete"))return;
    if(id===current?.tabId || youtubeId(change.url || tab.url))void refresh();
  });
  chrome.tabs.onActivated?.addListener(()=>{if(enabled)void refresh();});
  return value=>{
    if(enabled===value)return;
    enabled=value;
    void refresh();
  };
}

export async function bindCapture(feedback){
  const enableYouTube=bindYouTube();
  const saved=await chrome.storage.local.get(["capture","captureWarning"]);
  let settings=captureSettings(saved.capture);
  $("captureWarning").hidden=!saved.captureWarning;
  $("captureDismiss").onclick=()=>chrome.storage.local.remove("captureWarning").catch(()=>feedback(t("storageError"),true));
  const watch=$("captureWatch"),types=$("captureTypes"),min=$("captureMin");
  const required=chrome.runtime.getManifest().host_permissions || [];
  const allPages=$("captureOnPage"),thisPage=$("capturePageSite");
  const [tab]=await chrome.tabs.query({active:true,currentWindow:true}).catch(()=>[]);
  const site=tab?.incognito===false?ruleHost(publicSource(tab.url)?.hostname):null;
  let broad=await chrome.permissions.contains(pageAccess).catch(()=>false);
  chrome.permissions.onRemoved?.addListener(async()=>{
    broad=await chrome.permissions.contains(pageAccess).catch(()=>false);
    render();
  });
  const approved=rules=>siteOrigins(rules,required);
  const requestAccess=access=>chrome.permissions.request(access).catch(()=>false);
  async function release(rules,pages=[]){
    if(broad)return;
    const origins=releasableOrigins([...approved(rules),...pages.map(host=>"https://"+host+"/*")],required,settings);
    if(origins.length)await chrome.permissions.remove({origins});
  }
  async function changeRules(rules){
    const previous=settings.rules;
    const kept=approved(rules);
    const revoked=previous.filter(rule=>approved([rule]).some(origin=>!kept.includes(origin)));
    await save({rules});
    if(revoked.length)await release(revoked).catch(()=>feedback(t("captureAccess"),true));
  }
  function render(){
    $("showMedia").hidden=!settings.media;
    $("captureMenu").checked=settings.menu;
    $("captureMedia").checked=settings.media;
    allPages.checked=settings.onPage;
    thisPage.checked=settings.pageSites.includes(site);
    $("pageSiteLine").hidden=settings.onPage || !site;
    $("youtubePage").hidden=settings.onPage || thisPage.checked || !/^(?:www\.|m\.)?youtube\.com$/.test(site);
    $("pageSiteHost").textContent=site || "";
    $("pageGranted").hidden=settings.onPage || !broad;
    $("pageSites").replaceChildren(...settings.pageSites.filter(host=>host!==site && !settings.onPage).map(host=>{
      const row=document.createElement("div"),label=document.createElement("b"),remove=document.createElement("button");
      label.textContent=host;
      label.dir="ltr";
      remove.className="mini";
      remove.textContent=t("remove");
      remove.setAttribute("aria-label",t("remove")+" "+host);
      remove.onclick=()=>removePage(host);
      row.append(label,remove);
      return row;
    }));
    $("captureYouTube").checked=settings.youtube;
    enableYouTube(settings.youtube);
    watch.checked=settings.watch;
    $("captureRules").hidden=!settings.watch;
    $("captureDefault").value=settings.action;
    min.value=settings.min;
    types.value=settings.types.join(", ");
    $("captureOverrides").replaceChildren(...settings.rules.map(({host,action})=>{
      const row=document.createElement("div"),label=document.createElement("b");
      const value=document.createElement("span"),remove=document.createElement("button");
      label.textContent=host;
      label.dir="ltr";
      value.textContent=actionLabel(action);
      remove.textContent=t("remove");
      remove.className="mini";
      remove.setAttribute("aria-label",t("remove")+" "+host);
      remove.onclick=()=>changeRules(settings.rules.filter(rule=>rule.host!==host));
      row.append(label,value,remove);
      return row;
    }));
  }
  async function save(patch){
    settings=captureSettings({...settings,...patch});
    render();
    try{await chrome.storage.local.set({capture:settings});}
    catch{
      feedback(t("storageError"),true);
      settings=captureSettings((await chrome.storage.local.get("capture").catch(()=>({}))).capture);
      render();
    }
  }
  async function removePage(host){
    await save({pageSites:settings.pageSites.filter(value=>value!==host)});
    await release([],[host]).catch(()=>feedback(t("pageAccess"),true));
  }
  allPages.onchange=async()=>{
    allPages.disabled=true;
    try{
      if(allPages.checked){
        if(!await requestAccess(pageAccess)){render();return feedback(t("pageAccess"),true);}
        broad=true;
      }
      // Removing https://*/* programmatically would revoke required game
      // hosts on Chromium. Disabling unregisters the script immediately.
      await save({onPage:allPages.checked});
    }finally{allPages.disabled=false;}
  };
  $("youtubePage").onclick=()=>changePageSite(true);
  thisPage.onchange=()=>changePageSite(thisPage.checked);
  async function changePageSite(enable){
    $("youtubePage").disabled=thisPage.disabled=true;
    try{
      if(!site || settings.onPage)return render();
      if(!enable)return await removePage(site);
      if(settings.pageSites.length>=50){render();return feedback(t("captureRuleInvalid"),true);}
      if(!await requestAccess({origins:["https://"+site+"/*"]})){render();return feedback(t("pageAccess"),true);}
      await save({pageSites:[...settings.pageSites,site]});
    }finally{$("youtubePage").disabled=thisPage.disabled=false;}
  }
  $("captureMenu").onchange=e=>save({menu:e.target.checked});
  $("captureYouTube").onchange=e=>save({youtube:e.target.checked});
  $("captureMedia").onchange=e=>save({media:e.target.checked});
  watch.onchange=async()=>{
    watch.disabled=true;
    try{
      if(watch.checked){
        const origins=approved(settings.rules);
        if(!await requestAccess(origins.length?{...captureAccess,origins}:captureAccess)){
          watch.checked=false;
          feedback(t("captureAccess"),true);
          return;
        }
        await save({watch:true});
        $("captureSiteForm").scrollIntoView({block:"nearest"});
      }else{
        await save({watch:false});
        // The downloads permission may already serve the game attachment watcher.
        await release(settings.rules);
      }
    }catch{
      watch.checked=false;
      feedback(t("captureAccess"),true);
    }finally{watch.disabled=false;}
  };
  $("captureDefault").onchange=e=>save({action:e.target.value});
  min.onchange=()=>{
    if(min.value && !min.reportValidity()){min.value=settings.min;return;}
    void save({min:Number(min.value)});
  };
  types.onchange=()=>{
    const values=[...new Set(types.value.toLowerCase().split(/[,\s]+/).filter(Boolean).map(x=>x.replace(/^\./,"")))];
    if(captureSettings({types:values}).types.length!==values.length){
      types.value=settings.types.join(", ");
      return feedback(t("captureTypeInvalid"),true);
    }
    void save({types:values});
  };
  $("captureSiteForm").onsubmit=async e=>{
    e.preventDefault();
    const input=$("captureSite"),host=ruleHost(input.value.trim());
    const rules=settings.rules.filter(rule=>rule.host!==host);
    if(!host || rules.length>=50)return feedback(t("captureRuleInvalid"),true);
    const rule={host,action:$("captureChoice").value};
    if(rule.action!=="browser"){
      const origins=approved([rule]);
      if(!origins.length)return feedback(t("captureRuleInvalid"),true);
      if(!await requestAccess({origins}))return feedback(t("captureAccess"),true);
      if(!settings.watch){await release([rule]);return;}
    }
    rules.push(rule);
    input.value="";
    await changeRules(rules);
  };
  $("showMedia").onclick=scan;
  $("closeMedia").onclick=()=>$("mediaDialog").close();
  $("mediaDialog").onclose=()=>$("mediaChoices").replaceChildren();
  chrome.storage.onChanged.addListener((changes,area)=>{
    if(area!=="local")return;
    if(changes.captureWarning)$("captureWarning").hidden=!changes.captureWarning.newValue;
    if(changes.capture)settings=captureSettings(changes.capture.newValue);
    if(changes.capture || changes.settings?.oldValue?.language!==changes.settings?.newValue?.language)render();
  });
  render();
}
