import {captureAccess,captureSettings,inspectTab,mediaChoices,publicSource,ruleHost,siteOrigins,validName} from "../core/capture.js";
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

export async function bindCapture(feedback){
  const saved=await chrome.storage.local.get(["capture","captureWarning"]);
  let settings=captureSettings(saved.capture);
  $("captureWarning").hidden=!saved.captureWarning;
  $("captureDismiss").onclick=()=>chrome.storage.local.remove("captureWarning").catch(()=>feedback(t("storageError"),true));
  const watch=$("captureWatch"),types=$("captureTypes"),min=$("captureMin");
  const required=chrome.runtime.getManifest().host_permissions || [];
  const approved=rules=>siteOrigins(rules,required);
  const requestAccess=access=>chrome.permissions.request(access).catch(()=>false);
  async function release(rules){
    const origins=approved(rules);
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
  $("captureMenu").onchange=e=>save({menu:e.target.checked});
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
