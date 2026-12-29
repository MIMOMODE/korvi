// Browser downloads are a separate, opt-in path. The game extraction queue,
// its ready links and torrent attachment watcher remain the only game owners.
export const captureAccess={permissions:["downloads"]};
export const actions=["ask","browser","korvi"];
const excluded=["fitgirl-repacks.site","dodi-repacks.site","online-fix.me","fuckingfast.co",
  "filekeeper.net","datanodes.to","zovo.to","torrents-csv.com","swiftuploads.com","up-4ever.net",
  "filecrypt.cc","jdownloader.org","api.github.com","release-assets.githubusercontent.com","objects.githubusercontent.com"];
const subdomain=(host,domain)=>host===domain || host.endsWith("."+domain);
const supported=/\.(zip|rar|7z|tar|gz|bz2|xz|zst|bin|iso|dat|pdf|mp4|webm|mkv|flac|mp3|png|jpe?g|webp|txt|m4a|ogg|wav|opus|aac|mov|m4v|ts|mka|vtt|srt)$/i;
const unsafe=/\.(?:exe|msi|cmd|bat|js|vbs|ps1|com|dll|cpl|hta|pif|scr|reg|lnk|url|torrent|crx|xpi)(?:\.|$)/i;
export const mediaKinds=["video","audio","hls","dash"];

export function publicSource(value){
  if(typeof value!=="string" || !value || value.length>8192 || /[\u0000-\u0020\\]/.test(value))return;
  try{
    const url=new URL(value),host=url.hostname;
    if(url.protocol!=="https:" || url.port || url.username || url.password ||
       !host.includes(".") || host.endsWith(".") || /(?:^|\.)\d+$|\.(?:localhost|local|internal|home|lan|arpa)$/i.test(host))return;
    url.hash="";
    return url;
  }catch{}
}

function excludedSite(url){
  return !url || excluded.some(domain=>subdomain(url.hostname,domain)) ||
    /^tunnel[0-9]{1,4}\.dlproxy\.uk$/.test(url.hostname) ||
    url.hostname==="github.com" && /^\/mimomode\/korvi(?:\/|$)/i.test(url.pathname);
}
export function ruleHost(raw){
  if(typeof raw!=="string" || /[^\p{L}\p{N}.-]/u.test(raw) || raw.length>253)return;
  const url=publicSource("https://"+raw);
  if(!excludedSite(url) && !excluded.some(host=>subdomain(host,url.hostname)) &&
      !/^(com|org|net|co|ac|edu|gov)\.[a-z]{2}$/i.test(url.hostname) && url.hostname.split(".").every(s=>s.length>=1 && s.length<=63 && !s.startsWith("-") && !s.endsWith("-")))return url.hostname;
}

// Never remove a wildcard covering required game origins. Chromium can drop
// those narrower permissions along with the optional wildcard. Use only
// specific, user-entered sites outside every mandatory origin.
export function siteOrigins(rules,required=[]){
  const protectedDomains=required.map(pattern=>{
    try{return new URL(pattern).hostname.replace(/^\*\./,"");}catch{return "";}
  });
  return [...new Set(rules.filter(rule=>rule.action!=="browser").map(rule=>ruleHost(rule.host))
    .filter(host=>host && !protectedDomains.some(base=>subdomain(base,host) || subdomain(host,base)))
    .map(host=>"https://*."+host+"/*"))];
}
// Never remove an origin that also backs a game, a retained site rule or
// a player. Removing a broad host in Chromium can drop narrower grants too.
export function releasableOrigins(origins,required,settings){
  if(settings.onPage)return [];
  const keep=[...required,...(settings.watch?siteOrigins(settings.rules,required):[]),
    ...settings.pageSites.map(host=>"https://"+host+"/*")];
  const base=pattern=>new URL(pattern).hostname.replace(/^\*\./,"");
  return origins.filter(pattern=>base(pattern)!=="*" && !keep.some(other=>
    subdomain(base(pattern),base(other)) || subdomain(base(other),base(pattern))));
}
export function domainAction(url,settings){
  const host=publicSource(url)?.hostname;
  const rule=host && settings.rules.find(r=>subdomain(host,r.host));
  if(!rule)return "browser";
  return rule.action==="default"?settings.action:rule.action;
}

export function captureSettings(value={}){
  const rules=[];
  for(const rule of Array.isArray(value?.rules)?value.rules.slice(0,50):[]){
    const host=ruleHost(rule?.host);
    if(host && (actions.includes(rule.action) || rule.action==="default") && !rules.some(r=>r.host===host))rules.push({host,action:rule.action});
  }
  const pageSites=Array.isArray(value?.pageSites)?
    [...new Set(value.pageSites.slice(0,50).map(ruleHost).filter(Boolean))]:[];
  return {menu:value?.menu===true,media:value?.media===true,watch:value?.watch===true,youtube:value?.youtube!==false,
    onPage:value?.onPage===true,pageSites,
    action:actions.includes(value?.action)?value.action:"ask",
    min:Number.isInteger(value?.min) && value.min>=0 && value.min<=1048576?value.min:0,
    types:Array.isArray(value?.types)?[...new Set(value.types.filter(type=>typeof type==="string" &&
      supported.test("x."+type) && /^[a-z0-9]+$/.test(type)))]:[],
    rules:rules.sort((a,b)=>b.host.length-a.host.length)};
}

export function mediaKind(raw,mime=""){
  const url=publicSource(raw);
  if(!url)return;
  const name=url.pathname,type=mime.split(";")[0].toLowerCase().trim();
  if(/\.m3u8$/i.test(name) || /^application\/(?:x-mpegurl|vnd\.apple\.mpegurl)$/.test(type))return "hls";
  if(/\.mpd$/i.test(name) || type==="application/dash+xml")return "dash";
  if(/\.(mp4|webm|m4v|mov|mkv)$/i.test(name) || /^video\/(?:mp4|webm|quicktime|x-matroska)$/.test(type))return "video";
  if(/\.(mp3|flac|wav|m4a|ogg|aac|opus)$/i.test(name) || /^audio\/(?:aac|mp4|mpeg|flac|ogg|wav|webm)$/.test(type))return "audio";
}
export function validName(name){
  return typeof name==="string" && name.length<=200 && name===name.trim() &&
    !/[<>:"/\\|?*\0-\x1f\u202a-\u202e\u2066-\u2069]/.test(name) &&
    !/^(?:nul|con|aux|prn|lpt\d|com\d)\./i.test(name) && !unsafe.test(name) && supported.test(name);
}
// Only the display title is used. Drop path separators, bidi controls,
// executable suffixes and Windows device names before requesting a format.
export function outputName(title,format,fallback){
  const base=title.replace(/[<>:"/\\|?*\u0000-\u001f\u007f-\u009f\u202a-\u202e\u2066-\u2069]+/g," ")
    .replace(/\s+/g," ").slice(0,110).toWellFormed().replace(/^[. ]+|[. ]+$/g,"");
  const name=base+"."+format;
  return base && validName(name) && !/^(?:lpt|com)[¹²³]\./i.test(name)?name:fallback+"."+format;
}
export function sourceName(raw){
  try{
    const name=decodeURIComponent(new URL(raw).pathname.split("/").pop());
    if(validName(name))return name;
  }catch{}
  return "";
}

// Reject redirects for browser takeover. DownloadItem carries no HTTP method,
// so an eligible browser GET must also have an independent recent observation.
export function candidate(item,settings){
  if(!settings.watch || !Number.isInteger(item?.id) || item.id<0 || item.incognito!==false ||
     item.state!=="in_progress" || item.danger!=="safe" || item.byExtensionId || item.byExtensionName ||
     item.error || (item.method && item.method!=="GET") || !Number.isFinite(Date.parse(item.startTime)))return;
  const url=publicSource(item.url);
  if(excludedSite(url) || item.finalUrl && publicSource(item.finalUrl)?.href!==url.href ||
     item.referrer && excludedSite(publicSource(item.referrer)))return;
  const name=item.filename?.split(/[\\/]/).pop();
  if(!validName(name) || /^korvi(?:[._-]|$)/i.test(name) || unsafe.test(url.pathname) ||
      /\.(m3u8|mpd)$/i.test(url.pathname) || /(?:html|javascript|msdownload|x-executable|bittorrent|mpegurl|dash\+xml)/i.test(item.mime||""))return;
  const ext=name.slice(name.lastIndexOf(".")+1).toLowerCase();
  if(settings.types.length && !settings.types.includes(ext))return;
  if(settings.min && !(item.totalBytes>=settings.min*1048576))return;
  const action=domainAction(url.href,settings);
  if(action!=="browser")return {action,name,source:url.href,total:item.totalBytes>0?item.totalBytes:0};
}

// Never copy headers, cookie data, tab contents or referrers to the desktop.
// Observations expire in memory and are consumed at most once.
export function getProofs(){
  const seen=new Map();
  const fresh=12000;
  let timer;
  function expire(){
    timer=undefined;
    const now=Date.now();
    for(const [url,record] of seen){
      const left=record.time+fresh-now;
      if(left<=0)seen.delete(url);
      else{
        timer=setTimeout(expire,left);
        timer.unref?.(); // Node tests need not keep a process open for expiry.
        break;
      }
    }
  }
  return {
    record(details){
      const url=publicSource(details.url);
      if(!url)return;
      const key=url.href;
      const old=seen.get(key);
      const safe=details.tabId>=0 && !details.incognito && details.method==="GET" &&
        [200,206].includes(details.statusCode) && !excludedSite(url) &&
        ![details.initiator,details.originUrl,details.documentUrl].some(v=>v && excludedSite(publicSource(v)));
      const time=Date.now();
      // Conflicting requests for one URL are indistinguishable to downloads.
      seen.delete(key);
      seen.set(key,{time,safe:safe && (!old || time-old.time>fresh)});
      if(seen.size>256)seen.delete(seen.keys().next().value);
      if(!timer)expire();
    },
    take(url){
      const entry=seen.get(url);
      seen.delete(url);
      const age=Date.now()-entry?.time;
      return !!entry?.safe && age>=0 && age<=fresh;
    },
    clear(){seen.clear();clearTimeout(timer);timer=undefined;}
  };
}

// An explicit click can offer a source without an extension. The Manager
// resolves Content-Disposition or opens its editable name / quality dialog.
export function manualSource(raw,media){
  const url=publicSource(raw);
  if(excludedSite(url) || unsafe.test(url.pathname))return;
  const kind=mediaKind(url.href) || (mediaKinds.includes(media)?media:undefined);
  return {source:url.href,name:sourceName(url.href),media:kind};
}

// Injected only on a user action in the active tab's top frame. This function
// must be self-contained for chrome.scripting.executeScript.
export function inspectTab(){
  const items=[];
  let protectedMedia=false;
  for(const tag of document.querySelectorAll("video,audio,source,a[href]")){
    if(items.length>=100)break;
    const player=tag.closest("video,audio");
    if(player?.mediaKeys){protectedMedia=true;continue;}
    const direct=tag.localName==="a";
    if(!player && !direct)continue;
    const source=direct?tag.href:tag.src || tag.currentSrc;
    if(!source?.startsWith("https://") || source.length>8192)continue;
    if(direct && !/\.(?:mp4|m4v|mkv|webm|mov|mp3|m4a|ogg|wav|aac|flac|opus|m3u8|mpd)(?:$|[?#])/i.test(source))continue;
    items.push({source,mime:(tag.type||"").slice(0,80),kind:player?.localName,
      width:tag.videoWidth || 0,height:tag.videoHeight || 0});
  }
  return {items,protectedMedia};
}

export function mediaChoices(items){
  const choices=new Map();
  for(const item of (Array.isArray(items)?items:[]).slice(0,100)){
    const kind=mediaKind(item.source,item.mime) || item.kind;
    if(!mediaKinds.includes(kind))continue;
    const link=manualSource(item.source,kind);
    if(!link || choices.has(link.source))continue;
    const size=item.width>0 && item.height>0?item.width+"×"+item.height:"";
    choices.set(link.source,{...link,size});
  }
  return [...choices.values()];
}
