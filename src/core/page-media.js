import {captureSettings,manualSource,publicSource,mediaKind,outputName} from "./capture.js";
import {chooseLanguage,problem,textFor} from "./i18n.js";
import {youtubeFile,youtubeId} from "./youtube.js";
import {manualHandoff} from "./handoff.js";

export const pageAccess={origins:["https://*/*"]};
const scriptId="korvi-page-media";
const youtubeDomain=/(^|\.)(youtube\.com|youtube-nocookie\.com|googlevideo\.com)$/;
const origin=host=>"https://"+host+"/*";

export function pageFile(action,frame){
  const {format,kind,title}=action;
  if(!["mp4","mp3"].includes(format) || typeof title!=="string" || title.length>2048)throw problem("badUrl");
  if(kind==="youtube"){
    const id=youtubeId(frame.href) || (/^(?:www\.)?youtube(?:-nocookie)?\.com$/.test(frame.hostname) &&
      /^\/embed\/([\w-]{11})\/?$/.exec(frame.pathname)?.[1]);
    if(!id || action.source!=="https://www.youtube.com/watch?v="+id)throw problem("youtubeChanged");
    return youtubeFile({id,title},format);
  }
  const link=manualSource(action.source);
  if(!link || !["file","hls","dash"].includes(kind) || youtubeDomain.test(frame.hostname) ||
      youtubeDomain.test(new URL(link.source).hostname))throw problem("captureUnsupported");
  const detected=mediaKind(link.source);
  if(detected && (["dash","hls"].includes(detected)?detected:"file")!==kind)throw problem("captureUnsupported");
  return {source:link.source,media:kind+"-"+format,name:outputName(title,format,"Korvi media")};
}

function localized(lang,detail){
  return detail?.key?textFor(lang,detail.key,...(detail.args || []).map(value=>localized(lang,value))):detail;
}

export function pageMediaWorker(api,native){
  let settings=captureSettings(),lang="en",ready=Promise.resolve(),enabled=[],initialized=false;
  const pending=new Set();
  const allowed=async pattern=>api.permissions.contains({origins:[pattern]}).catch(()=>false);

  // A registered script survives worker suspension. Only reinject when the
  // scope changes or a new extension build replaces an old isolated world.
  async function sync(force){
    const state=await api.storage.local.get(["capture","settings"]);
    const previous=settings,oldLanguage=lang;
    settings=captureSettings(state.capture);
    lang=chooseLanguage(state.settings?.language || globalThis.navigator?.language);
    if(!api.scripting?.getRegisteredContentScripts)return;
    const [installed]=await api.scripting.getRegisteredContentScripts({ids:[scriptId]});
    const all=settings.onPage && await allowed(pageAccess.origins[0]);
    const granted=all?settings.pageSites:await Promise.all(settings.pageSites.map(async host=>
      await allowed(origin(host))?host:null)).then(hosts=>hosts.filter(Boolean));
    enabled=all?pageAccess.origins:granted.map(origin).sort();
    if(all!==settings.onPage || granted.length!==settings.pageSites.length){
      // Revocation in browser settings takes effect before another click.
      // Do not overwrite edits made while the permission checks were pending.
      settings={...settings,onPage:all,pageSites:granted};
      const latest=await api.storage.local.get("capture");
      if(JSON.stringify(latest.capture)===JSON.stringify(state.capture))
        await api.storage.local.set({capture:settings});
    }
    const changed=JSON.stringify(enabled)!==JSON.stringify([...(installed?.matches || [])].sort());
    const refresh=initialized && (oldLanguage!==lang || previous.youtube!==settings.youtube);
    initialized=true;
    if(!changed && (!enabled.length || (!force && !refresh)))return;
    const script={id:scriptId,matches:enabled,js:["src/on-page.js"],allFrames:true,
      runAt:"document_idle",persistAcrossSessions:true};
    if(!enabled.length)await api.scripting.unregisterContentScripts({ids:[scriptId]});
    else if(!installed)await api.scripting.registerContentScripts([script]);
    else if(changed || force)await api.scripting.updateContentScripts([script]);

    // Notify old frames even if their host permission has already gone.
    // The entire browser is never enumerated on routine worker wake-ups.
    const tabs=await api.tabs.query({});
    for(const tab of tabs){
      if(!Number.isInteger(tab.id) || tab.incognito!==false || tab.discarded)continue;
      if(installed && changed)await api.tabs.sendMessage(tab.id,{type:"pageMediaDisable"}).catch(()=>{});
      if(!enabled.length || !publicSource(tab.url))continue;
      if(!changed && !force){
        void api.tabs.sendMessage(tab.id,{type:"pageMediaRefresh"}).catch(()=>{});
        continue;
      }
      if(!settings.onPage && !enabled.includes(origin(new URL(tab.url).hostname)))continue;
      // Chromium can reject an all-frame injection when a nested frame
      // belongs to a different site. Still install in the permitted top frame.
      void inject(tab.id,script).catch(()=>{});
    }
  }
  async function inject(tabId,script){
    let target={tabId,allFrames:true};
    try{
      if(!script.matches.includes(pageAccess.origins[0])){
        // With a previously granted wildcard, an all-frame injection could
        // otherwise reach an unrelated embedded player on a selected site.
        const frames=await api.scripting.executeScript({target,func:patterns=>
          patterns.includes(location.origin+"/*"),args:[script.matches]});
        const frameIds=frames.filter(frame=>frame.result).map(frame=>frame.frameId);
        if(!frameIds.length)return;
        target={tabId,frameIds};
      }
      await api.scripting.executeScript({target,files:script.js});
    }catch{
      const tab=await api.tabs.get(tabId);
      const url=publicSource(tab.url);
      if(tab.incognito===false && url && (script.matches.includes(pageAccess.origins[0]) ||
          script.matches.includes(origin(url.hostname))))
        await api.scripting.executeScript({target:{tabId},files:script.js});
    }
  }
  function configure(force=false){
    ready=ready.catch(()=>{}).then(()=>sync(force));
    return ready;
  }
  function init(){
    api.storage.onChanged?.addListener((changes,area)=>{
      if(area==="local" && (changes.capture ||
          changes.settings?.oldValue?.language!==changes.settings?.newValue?.language))void configure().catch(()=>{});
    });
    api.permissions?.onRemoved?.addListener(()=>void configure().catch(()=>{}));
    api.permissions?.onAdded?.addListener(()=>void configure().catch(()=>{}));
    api.runtime.onInstalled?.addListener(()=>void configure(true).catch(()=>{}));
    return configure();
  }
  async function authorize(sender){
    await ready;
    const frame=publicSource(sender.url);
    if(!frame || sender.id!==api.runtime.id || sender.tab?.incognito!==false || !Number.isInteger(sender.tab.id) ||
        !Number.isInteger(sender.frameId) || sender.frameId<0 || (sender.origin && sender.origin!==frame.origin) ||
        (!enabled.includes(pageAccess.origins[0]) && !enabled.includes(origin(frame.hostname))) ||
        !await allowed(origin(frame.hostname)))throw problem("pageAccess");
    return frame;
  }
  // Chrome may keep the document's initial URL in sender.url after a
  // history.pushState navigation. Only accept the new path on that origin.
  async function currentFrame(sender,original){
    let href;
    if(sender.frameId===0)href=(await api.tabs.get(sender.tab.id)).url;
    else{
      const [frame]=await api.scripting.executeScript({
        target:{tabId:sender.tab.id,frameIds:[sender.frameId]},func:()=>location.href
      });
      href=frame?.result;
    }
    const current=publicSource(href);
    if(current?.origin!==original.origin)throw problem("pageChanged");
    return current;
  }
  async function validate(action,sender){
    const {source,kind,format}=action;
    const tab=await api.tabs.get(sender.tab.id);
    if(!tab.active || tab.incognito!==false || tab.pendingUrl)throw problem("pageChanged");
    const target={frameId:sender.frameId};
    if(sender.documentId && !api.runtime.getManifest().browser_specific_settings?.gecko)
      target.documentId=sender.documentId;
    // Only an isolated script with a pending trusted click can attest that
    // this exact player and format are still selected, including shadow DOM.
    const selected=await api.tabs.sendMessage(tab.id,{type:"pageMediaValidate",source,kind,format},target).catch(()=>false);
    if(selected!==true)throw problem("pageChanged");
  }
  async function handle(action,sender){
    try{
      const frame=await authorize(sender);
      if(action.type==="pageMediaInit")return {ok:true,data:{language:lang,youtube:settings.youtube}};
      if(action.type!=="pageMedia" || (action.kind==="youtube" && !settings.youtube))throw problem("pageAccess");
      const link=pageFile(action,action.kind==="youtube"?await currentFrame(sender,frame):frame);
      const key=link.source+"|"+link.media;
      if(pending.has(key) || pending.size>=8)throw problem("youtubePending");
      pending.add(key);
      try{
        await validate(action,sender);
        const youtube=action.kind==="youtube";
        if(!(youtube?await native.supportsYouTube():await native.supportsMediaFile()))throw problem("pageUpdate");
        await authorize(sender);
        if(youtube && !settings.youtube)throw problem("pageAccess");
        await validate(action,sender);
        return {ok:true,data:await manualHandoff(native.capture,link)};
      }finally{pending.delete(key);}
    }catch(error){
      return {ok:false,detail:localized(lang,error.detail) || textFor(lang,"pageChanged")};
    }
  }
  return {init,handle};
}
