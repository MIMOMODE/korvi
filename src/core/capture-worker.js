import {captureAccess,captureSettings,candidate,domainAction,getProofs,manualSource,publicSource,validName} from "./capture.js";
import {watchingYouTube,youtubeFile} from "./youtube.js";
import {browserHandoff,manualHandoff,recoverBrowser} from "./handoff.js";
import {problem,textFor,chooseLanguage} from "./i18n.js";

const menuId="korvi-download",prefix="offer.",timeout=45000;
const delay=ms=>new Promise(resolve=>setTimeout(resolve,ms));
const token=id=>typeof id==="string" && /^[a-f0-9-]{36}$/.test(id);

// Event handlers are independent of the game queue. The ordinary download
// listener never processes game links, saved attachments or private tabs.
export function captureWorker(api,native){
  let settings=captureSettings(),lang="en",recovering,initialized=false;
  let changing=Promise.resolve();
  const proofs=getProofs(),running=new Set(),accepting=new Set(),offers=new Map();
  let opening=0,permissionRevision=0;
  const home=api.runtime.getURL("index.html"),send=native.capture;
  async function canWatch(){
    return settings.watch && !!api.downloads?.onCreated && !!api.webRequest?.onHeadersReceived &&
      await api.permissions.contains(captureAccess).catch(()=>false);
  }
  async function allowedSite(url){
    return domainAction(url,settings)!=="browser" &&
      await api.permissions.contains({origins:[new URL(url).origin+"/*"]}).catch(()=>false);
  }
  async function offer(id){
    if(!token(id))throw problem("captureGone");
    const record=(await api.storage.session.get(prefix+id))[prefix+id];
    if(!record || record.until<Date.now() || !(record.link || record.error?settings.menu:settings.watch))
      throw problem("captureGone");
    return record;
  }
  async function show(entry){
    // A burst of downloads should not cover the screen with prompts.
    // Excess requests continue in the browser without interruption.
    if(!entry.link && !entry.error && offers.size+opening>=3)return;
    const id=crypto.randomUUID();
    opening++;
    try{
      await api.storage.session.set({[prefix+id]:{...entry,until:Date.now()+timeout}});
      const window=await api.windows.create({url:home+"?capture="+id,type:"popup",width:486,height:382});
      offers.set(window.id,id);
    }catch{await api.storage.session.remove(prefix+id);}
    finally{opening--;}
  }
  async function handoff(item){
    const key=item.id,revision=permissionRevision;
    if(!await canWatch() || !await allowedSite(item.url) || running.size>=4 || running.has(key))return false;
    running.add(key);
    try{return await browserHandoff(api,send,item,()=>revision===permissionRevision?settings:{watch:false});}
    finally{running.delete(key);}
  }
  async function observed(item){
    if(!settings.watch || item.state!=="in_progress" || item.paused || item.incognito!==false ||
        !proofs.take(publicSource(item.url)?.href) || !await canWatch() || !await allowedSite(item.url))return;
    // Chromium can emit onCreated before a target filename is determined.
    for(const wait of [100,300,600]){
      if(item.filename && (!settings.min || item.totalBytes>0))break;
      await delay(wait);
      [item]=await api.downloads.search({id:item.id});
      if(!item || item.paused || item.state!=="in_progress")return;
    }
    const result=candidate(item,settings);
    if(!result)return;
    if(result.action==="ask"){
      // Closing the prompt or not responding leaves the download running.
      await show({id:item.id,startTime:item.startTime,name:result.name,
        host:new URL(result.source).hostname,total:result.total});
    }else await handoff(item);
  }
  const record=details=>void changing.then(()=>{
    if(settings.watch && domainAction(details.url,settings)!=="browser")proofs.record(details);
  }).catch(()=>{});
  const created=item=>void changing.then(()=>observed(item)).catch(()=>{});
  function watch(enabled){
    const requests=api.webRequest?.onHeadersReceived,downloads=api.downloads?.onCreated;
    if(enabled){
      if(!requests.hasListener(record))requests.addListener(record,
        {urls:["https://*/*"],types:["main_frame","sub_frame","other"]});
      if(!downloads.hasListener(created))downloads.addListener(created);
    }else{
      requests?.removeListener?.(record);
      downloads?.removeListener?.(created);
      proofs.clear();
    }
  }
  function menu(){
    if(!api.contextMenus)return;
    api.contextMenus.remove(menuId,()=>{
      void api.runtime.lastError;
      if(settings.menu)api.contextMenus.create({id:menuId,title:textFor(lang,"captureMenu"),
        contexts:["link","image","video","audio"],documentUrlPatterns:["https://*/*"],
        targetUrlPatterns:["https://*/*"]},()=>void api.runtime.lastError);
    });
  }
  function configure(){
    changing=changing.catch(()=>{}).then(async()=>{
      const saved=await api.storage.local.get(["capture","settings"]);
      const next=captureSettings(saved.capture);
      const nextLanguage=chooseLanguage(saved.settings?.language || globalThis.navigator?.language);
      const updateMenu=!initialized || next.menu!==settings.menu || lang!==nextLanguage;
      initialized=true;
      lang=nextLanguage;
      settings=next;
      if(updateMenu)menu();
      if(settings.watch && !await canWatch()){
        settings={...settings,watch:false};
        await api.storage.local.set({capture:settings});
      }
      watch(settings.watch);
    });
    return changing;
  }
  function recover(){
    if(recovering)return recovering;
    recovering=(async()=>{
      if(!api.downloads?.search || !await api.permissions?.contains({permissions:["downloads"]}))return;
      await recoverBrowser(api,send);
    })().finally(()=>{recovering=null;});
    return recovering;
  }
  function init(){
    // MV3 can awaken on the very first download. Bind synchronously when
    // downloads permission exists. Dispatch waits for consent and recovery,
    // and configure removes the listeners if ordinary takeover is disabled.
    if(api.downloads?.onCreated && api.webRequest?.onHeadersReceived)watch(true);
    const pending=recover().catch(()=>{});
    changing=changing.then(()=>pending);
    return configure();
  }
  api.storage.onChanged?.addListener((changes,area)=>{
    if(area==="local" && (changes.capture || changes.settings))void configure().catch(()=>{});
  });
  api.permissions?.onRemoved?.addListener(()=>{
    permissionRevision++;
    proofs.clear();
    void configure().catch(()=>{});
  });
  api.permissions?.onAdded?.addListener(()=>{
    if(!running.size)void recover().catch(()=>{});
  });
  api.windows?.onRemoved?.addListener(id=>{
    const key=offers.get(id);
    if(key)void api.storage.session.remove(prefix+key).catch(()=>{});
    offers.delete(id);
  });
  api.contextMenus?.onClicked.addListener((info,tab)=>{
    if(info.menuItemId!==menuId || !tab || tab.incognito!==false)return;
    void changing.then(async()=>{
      if(!settings.menu)return;
      const link=manualSource(info.srcUrl || info.linkUrl,info.mediaType);
      if(link)await show({link,host:new URL(link.source).hostname,name:link.name});
      else await show({error:true});
    }).catch(()=>{});
  });
  async function handle(action,sender){
    if(sender.id!==api.runtime.id)throw problem("badUrl");
    await changing;
    if(action.type==="captureYouTube"){
      if(sender.url!==home || sender.tab?.incognito || !settings.youtube ||
          !Number.isInteger(action.tabId) || typeof action.id!=="string" || !/^[\w-]{11}$/.test(action.id) ||
          !["mp4","mp3"].includes(action.format))throw problem("badUrl");
      const key=action.id+"."+action.format;
      if(accepting.has(key))throw problem("youtubePending");
      accepting.add(key);
      try{
        if(!await native.supportsYouTube())throw problem("youtubeUpdate");
        // A slow native startup can outlive a SPA navigation. Re-read the
        // active player and derive the URL and filename here, never from UI.
        const current=await watchingYouTube(api);
        if(!settings.youtube || current?.id!==action.id || current.tabId!==action.tabId)throw problem("youtubeChanged");
        if(current.issue)throw problem(current.issue);
        return await manualHandoff(send,youtubeFile(current,action.format));
      }finally{accepting.delete(key);}
    }
    if(action.type==="captureMedia" && sender.url===home && settings.media && !sender.tab?.incognito){
      const link=manualSource(action.source,action.media);
      if(!link || !link.media)throw problem("captureUnsupported");
      return manualHandoff(send,link);
    }
    const id=action.token;
    if(!token(id) || sender.url!==home+"?capture="+id || sender.tab?.incognito)throw problem("badUrl");
    const entry=await offer(id);
    if(entry.error)throw problem("captureUnsupported");
    if(action.type==="captureInfo"){
      return {name:entry.name,host:entry.host,total:entry.total,manual:!!entry.link,media:entry.link?.media,
        until:entry.until};
    }
    if(action.type!=="captureAccept" || accepting.has(id))throw problem("captureGone");
    accepting.add(id);
    try{
      if(entry.link){
        const link={...entry.link};
        const name=String(action.name || "").trim();
        if(name && !validName(name))throw problem("managerFileName");
        link.name=name;
        return await manualHandoff(send,link,id);
      }
      const [item]=await api.downloads.search({id:entry.id});
      const current=candidate(item,settings);
      if(!current || current.action!=="ask" || current.name!==entry.name ||
          new URL(current.source).hostname!==entry.host || item.startTime!==entry.startTime || item.paused)
        throw problem("captureGone");
      if(await handoff(item))return "committed";
      return (await api.storage.local.get("captureWarning")).captureWarning?"uncertain":"browser";
    }finally{
      accepting.delete(id);
      await api.storage.session.remove(prefix+id);
    }
  }
  return {init,handle};
}
