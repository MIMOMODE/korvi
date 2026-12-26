import {releaseDetails,baseTitle} from "./release.js";
import {articleURL,articleDownloads,sites,gameURL} from "./sources.js";
import {parseMarkup} from "./markup.js";
import {msg,problem} from "./i18n.js";
import {decryptPaste, readLimited} from "./privatebin.js";

const FG = "fitgirl-repacks.site";
const PASTE = "paste." + FG;
const FF = "fuckingfast.co";
const natural = new Intl.Collator("fr", {numeric:true, sensitivity:"base"});
const clean = s => s.replace(/[\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g," ").trim();

export function sourceURL(raw) {
  let value = raw.trim();
  if (!value) throw problem("emptyUrl");
  if (!/^https?:\/\//i.test(value)) value = "https://" + value;
  let url;
  try { url = new URL(value); } catch {}
  if (!url || !["https:","http:"].includes(url.protocol) || url.username || url.password || url.port ||
      ![...sites, "www." + FG, PASTE, FF].includes(url.hostname)) {
    throw problem("badUrl");
  }
  url.protocol = "https:";
  if(sites.slice(1).includes(url.hostname)){
    if(!articleURL(url)) throw problem("oneGame");
    return url;
  }
  if (url.hostname === FF) {
    const item = candidate(url.href);
    if (!item || item.direct) throw problem("badPart");
    return url;
  }
  if (url.hostname === PASTE) {
    if (url.pathname !== "/" || !/^\?[a-f0-9]{16}$/i.test(url.search) ||
        !/^#(?:-)?[1-9A-HJ-NP-Za-km-z]{30,44}$/.test(url.hash)) {
      throw problem("badKey");
    }
  } else {
    url.hostname = FG;
    url.hash = "";
    const postId = url.searchParams.get("p");
    if (url.pathname === "/" && /^\d+$/.test(postId ?? "")) {
      url.search = "?p=" + postId;
    } else {
      url.search = "";
      if (!/^\/[a-z0-9%_-]+\/?$/i.test(url.pathname) || /^\/(?:page|category|tag|author|feed|wp-.*|upcoming-repacks.*)\/?$/i.test(url.pathname)) {
        throw problem("oneGame");
      }
      if (!url.pathname.endsWith("/")) url.pathname += "/";
    }
  }
  return url;
}

export function directURL(raw) {
  if (!raw || raw.length > 8192 || /[\s\\]/.test(raw)) return null;
  try {
    const url = new URL(raw, "https://" + FF);
    if (url.protocol === "https:" && !url.username && !url.password && !url.port &&
        (url.hostname === FF || url.hostname.endsWith("." + FF)) && /^\/dl\/[^/]/.test(url.pathname)) {
      return url.href;
    }
  } catch {}
  return null;
}

function urlLabel(value) {
  try {return clean(decodeURIComponent(value));} catch {return clean(value);}
}

function candidate(raw, label = "") {
  let url;
  try {url = new URL(raw, "https://" + FG);} catch {return;}
  if (url.username || url.password || url.port || !/^https?:$/.test(url.protocol)) return;
  url.protocol = "https:";
  const direct = directURL(url.href);
  const id = url.pathname.match(/^\/(?:f\/)?([a-z0-9_-]{4,80})\/?$/i)?.[1];
  if (!direct && (url.hostname !== FF || !id || /^(?:login|privacy|terms|about|contact|files|support|signup|report|register|premium|faq|abuse|download)$/i.test(id))) return;
  const fragment = urlLabel(url.hash.slice(1));
  const text = clean(label);
  const name = (fragment || (/\.(?:rar|zip|7z|bin|exe|\d{3})(?:\s|$)/i.test(text) ? text : "") ||
                (direct ? urlLabel(url.pathname.split("/").pop()) : "FF " + id)).slice(0,400);
  const type = /(?:selective|language|voice-?pack)/i.test(name) ? "Langue" :
               /optional|bonus|soundtrack/i.test(name) ? "Option" : "Jeu";
  return {id:direct || id, name, type, page:url.href, direct, state:direct ? "ready" : "waiting"};
}

export function listFromText(text) {
  const urls = text.replaceAll("&amp;","&").replaceAll("\\/","/")
    .match(/(?:https?:)?\/\/(?:[a-z0-9-]+\.)*fuckingfast\.co\/[^\s"'<>\x60\[\]]+/gi) || [];
  return urls.map(x => candidate(x.replace(/[),;.]+$/,""))).filter(Boolean);
}

export function combine(items) {
  const byId = new Map();
  for (const item of items) {
    if (!item) continue;
    const old = byId.get(item.id);
    if (!old || (!old.page.includes("#") && item.page.includes("#"))) byId.set(item.id,item);
  }
  const types = ["Jeu","Langue","Option"];
  return [...byId.values()].sort((a,b) => types.indexOf(a.type)-types.indexOf(b.type) || natural.compare(a.name,b.name));
}

export function gaps(items) {
  const groups = new Map();
  for (const item of items) {
    const part = item.name.match(/^(.*?)[._ -]part[._ -]?(\d{1,5})\.(rar|7z|zip)$/i);
    if (!part || Number(part[2]) === 0) continue;
    const key = part[1].toLowerCase() + "." + part[3].toLowerCase();
    if (!groups.has(key)) groups.set(key,new Set());
    groups.get(key).add(Number(part[2]));
  }
  const missing = [];
  for (const numbers of groups.values()) {
    const max = Math.max(...numbers);
    for (let i = 1; i < max && missing.length < 10; i++) if (!numbers.has(i)) missing.push(i);
  }
  return missing;
}

// Les correspondances se font sur le nom complet, extension et numéro inclus.
export const mirrorNames = Object.freeze({datanodes:"DataNodes",filekeeper:"FileKeeper"});

function mirrorInfo(href) {
  try {
    const url = new URL(href);
    if (url.protocol !== "https:" || url.username || url.password || url.port || url.search || url.hash) return;
    const key = url.hostname === "datanodes.to" ? "datanodes" : url.hostname === "filekeeper.net" ? "filekeeper" : "";
    const match = /^\/[a-z0-9_-]{4,80}\/([^/]+)$/i.exec(url.pathname);
    if (!key || !match) return;
    const name = decodeURIComponent(match[1]).normalize("NFC");
    if (!name || name.length >= 400 || /[\\/\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/.test(name)) return;
    return {name,key,href:url.href};
  } catch {return;}
}

export function mirrorURL(item,key) {
  const href = item.mirrors?.[key];
  if (!href) return null;
  const info = mirrorInfo(href);
  return info && info.key === key && info.name === item.name.normalize("NFC") ? info.href : null;
}

export function mirrorsFromText(text) {
  const map = new Map(), ambiguous = new Set();
  const urls = text.replaceAll("&amp;","&").replaceAll("\\/","/")
    .match(/https:\/\/(?:filekeeper\.net|datanodes\.to)\/[^\s'<>"\x60\[\]]+/gi) || [];
  for (const raw of urls) {
    const info = mirrorInfo(raw.replace(/[),;.]+$/,""));
    if (!info) continue;
    const {key,name,href} = info;
    const identity = key + "/" + name;
    if (ambiguous.has(identity)) continue;
    const record = map.get(name) || {};
    if (record[key] && record[key] !== href) {
      delete record[key];
      ambiguous.add(identity);
    } else {
      record[key] = href;
    }
    map.set(name,record);
  }
  return map;
}

export function attachMirrors(items,mirrors,source) {
  let matched = 0;
  for (const item of items) {
    const extra = mirrors.get(item.name.normalize("NFC"));
    if (!extra) continue;
    const merged = {...item.mirrors};
    let found = false;
    for (const key of Object.keys(mirrorNames)) {
      if (source && source !== key) continue;
      const url = mirrorURL({name:item.name,mirrors:extra},key);
      if (url) {
        if (key === "datanodes" && url !== merged[key]) {
          item.dnStarted = undefined;
          item.dnIssue = "";
        }
        merged[key] = url;
        found = true;
      }
    }
    item.mirrors = merged;
    if (found) matched++;
  }
  return matched;
}

function standaloneItems(mirrors,provider) {
  const parts = [];
  for (const [name,record] of mirrors) {
    if (!record[provider] || !/\.(?:rar|zip|7z|bin|exe|\d{3})$/i.test(name)) continue;
    const type = /selective|language|voice-?pack/i.test(name) ? "Langue" :
      /optional|bonus|soundtrack/i.test(name) ? "Option" : "Jeu";
    parts.push({id:record[provider],name,type,mirrors:record,page:record[provider],
      onlyMirror:provider,direct:null,state:"mirror"});
  }
  return combine(parts);
}

// Le contenu analysé reste dans un modèle inerte, jamais dans l’interface.
// Keep remote images on a small allow-list. Do not import article HTML,
// arbitrary links, credentials, or page scripts into the popup.
export function coverURL(raw){
  try {
    const url=new URL(raw,"https://fitgirl-repacks.site");
    if(url.protocol!=="https:" || url.username || url.password || url.port || url.href.length>650) return;
    if(!/^(?:[a-z0-9-]+\.imageban\.ru|fitgirl-repacks\.site|cdn\.cloudflare\.steamstatic\.com|shared\.fastly\.steamstatic\.com)$/i.test(url.hostname)) return;
    if(!/\.(?:png|jpe?g|webp|avif)$/i.test(url.pathname)) return;
    url.hash="";
    url.search="";
    return url.href;
  } catch {return;}
}

function metadata(doc,root,title,source) {
  const date=doc.querySelector("time[datetime]")?.getAttribute("datetime") ||
    doc.querySelector('meta[property="article:published_time"]')?.getAttribute("content");
  const images=[root.querySelector("img.alignleft"),doc.querySelector("img.wp-post-image"),
    doc.querySelector('meta[property="og:image"]'),root.querySelector("img")];
  const cover=images.filter(Boolean).map(img=>coverURL(img.getAttribute("data-src") ||
    img.getAttribute("content") || img.getAttribute("src"))).find(Boolean);
  const version=title.match(/\b(?:v(?:er(?:sion)?\.?)?\s*\d+(?:\.\d+){1,6}[\w.-]*|build\s*#?\d{3,})\b/i)?.[0];
  const heading=root.querySelector("h2,h3")?.textContent || "";
  const number=heading.match(/#\d{2,6}\b/)?.[0];
  const published=/^\d{4}-\d\d-\d\d/.test(date) && Number.isFinite(Date.parse(date)) ? date.slice(0,10) : undefined;
  const release={};
  if(source.hostname==="dodi-repacks.site"){
    const updates=[...root.querySelectorAll('li a[href^="https://zovo.to/"]')]
      .map(a=>a.closest("li").textContent.trim()).filter(s=>s.length<150 && /\bupdates?\s+v\d/i.test(s));
    // textContent joins adjacent lines, turning "v2.8<br>Repack" into a
    // single token. Preserve the article's block boundaries for parsing.
    for(const node of root.querySelectorAll("br,p,li,h2,h3,h4"))node.after("\n");
    Object.assign(release,releaseDetails(root.textContent,title,updates));
  }
  if(source.hostname==="online-fix.me"){
    // The mod and game can have different versions on the same page.
    for(const node of root.querySelectorAll("br,p,li"))node.after("\n");
    const versions=new Set(Array.from(root.textContent.matchAll(
      /(?:game\s+version|версия\s+игры)\s*:\s*(?:(build)\s*#?\s*|v\s*)?(\d+(?:\.\d+){0,6}(?:\.[\da-f]{7,40})?)(?=\s|$)/gi),
      m=>(m[1]?"Build ":"v")+m[2].toLowerCase()));
    if(versions.size===1)release.onlineVersion=[...versions][0];
    if(versions.size>1)release.versionConflict=true;
  }
  const display=release.onlineVersion || (release.separateUpdate ? release.baseVersion : version);
  return {cover,version:display,published,number,...release};
}

// Offer an alternative only for a single, unambiguous FitGirl article magnet.
// Keep tracker parameters from the page out of the native download request.
function fitGirlMagnet(root,source,title){
  if(source.origin!=="https://fitgirl-repacks.site" || !/^\/[\w-]+\/$/.test(source.pathname))return;
  const key=s=>s.normalize("NFKC").toLowerCase().replace(/[^\p{L}\p{N}]+/gu," ").trim();
  const version=s=>s.match(/\bv\d+(?:\.\d+)+/i)?.[0].toLowerCase();
  const name=title.split(/\s+[-–—]\s+v?\d/i)[0];
  const base=key(name.replace(/\(\d{4}\)/g,""));
  let hash,match=false;
  for(const a of root.querySelectorAll("a[href]")){
    const raw=a.getAttribute("href").trim();
    if(!/^magnet:/i.test(raw) || a.closest("aside,nav,.ad,.advertisement,[hidden],[aria-hidden=true],a[rel~=sponsored]"))continue;
    const params=new URL(raw).searchParams;
    const id=params.get("xt")?.match(/^urn:btih:([a-f0-9]{40})$/i)?.[1].toLowerCase();
    if(!id || params.getAll("xt").length!==1 || (hash && id!==hash))return;
    hash=id;
    const dn=params.get("dn") || "";
    const identity=key(dn.split(/\s*\(v\d/i)[0].replace(/\(\d{4}\)/g,"").replace(/\[FitGirl Repack\]$/i,""));
    if(base.length>=3 && identity===base && /\[FitGirl Repack(?:,\s*Selective Download[^\]]*)?\]/i.test(dn) && version(title)===version(dn))match=true;
  }
  if(!hash || !match)return;
  const magnet="magnet:?xt=urn:btih:"+hash;
  const filename=name.replace(/[\\/:*?"<>|]/g," ").replace(/\s+/g," ").trim().slice(0,155);
  return {name:filename+" [FitGirl Repack].torrent",page:magnet,direct:magnet,infoHash:hash,
    external:true,torrent:true,state:"ready",checked:true,preferred:true};
}

export function parseGame(html,source=new URL("https://fitgirl-repacks.site/")) {
  const doc = parseMarkup(html);
  const articles = doc.querySelectorAll(source.hostname==="online-fix.me"?'[itemprop="articleBody"]':"article .entry-content");
  if(source.hostname!==FG && !articles.length) throw problem("siteRestricted");
  if (articles.length > 1) throw problem("multiple");
  const root = articles[0] || doc.querySelector(".entry-content, article, main") || doc;
  root.querySelectorAll("script,style,aside,nav,footer,#comments,.comments-area,.comment-list,noscript").forEach(el=>el.remove());
  const title = clean(doc.querySelector(".entry-title")?.textContent || doc.querySelector("title")?.textContent?.replace(/ - FitGirl Repacks$/i,"") || doc.querySelector("h1")?.textContent || source.hostname);
  const files = [], pastes = new Set(), inline = [], mirrorPastes = new Map();
  for (const link of root.querySelectorAll("a[href]")) {
    const href = link.getAttribute("href").trim();
    const mirror = mirrorInfo(href);
    if (mirror) {
      inline.push(mirror.href);
      continue;
    }
    const entry = candidate(href, link.textContent);
    if (entry) { files.push(entry); continue; }
    if (!/^https?:\/\/paste\.fitgirl-repacks\.site\//i.test(href)) continue;
    const label = link.textContent + " " + (link.getAttribute("title") || "");
    const near = link.closest("li")?.textContent || link.parentElement?.textContent || "";
    const text = /file\s*keeper|data\s*nodes|fucking\s*fast|torrent/i.test(label) ? label :
      (near.length < 500 && (near.match(/file\s*keeper|data\s*nodes|fucking\s*fast/gi) || []).length === 1 ? near : label);
    if (/file\s*keeper|data\s*nodes/i.test(text)) {
      try {mirrorPastes.set(sourceURL(href).href,/file\s*keeper/i.test(text) ? "filekeeper" : "datanodes");} catch {}
      continue;
    }
    if (!/fucking\s*fast/i.test(text)) continue;
    try {pastes.add(sourceURL(href).href);} catch {}
  }
  // Conserver les URL écrites en clair, même si un <br> sépare deux lignes.
  const walker = root.ownerDocument.createTreeWalker(root,4);
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    if (!node.parentElement?.closest("a,style,script") && /fuckingfast\.co\//i.test(node.data)) {
      files.push(...listFromText(node.data));
    }
  }
  const hasLists=files.length || inline.length || pastes.size || mirrorPastes.size;
  const external=source.hostname===FG && hasLists ? {files:[],reviewLinks:[]} : articleDownloads(root,source);
  if(source.hostname===FG)external.files=external.files.filter(item=>item.torrent);
  const meta=metadata(doc,root,title,source);
  const fitGirlTorrent=hasLists?fitGirlMagnet(root,source,title):undefined;
  return {title:baseTitle(title,meta),meta,fitGirlTorrent,reviewLinks:external.reviewLinks,items:combine(files.concat(external.files)),pastes:[...pastes],mirrors:mirrorsFromText(inline.join("\n")),mirrorPastes:[...mirrorPastes]};
}

export function looksBlocked(text) {
  return /<title[^>]*>\s*(?:just a moment|attention required|un instant|security verification)|cf-chl-|challenge-platform\/h\/[bg]\/orchestrate/i.test(text);
}

async function getText(url, signal, json = false) {
  let response;
  try {
    response = await fetch(url, {
      signal:AbortSignal.any([signal,AbortSignal.timeout(25000)]),
      credentials:"include", referrerPolicy:"no-referrer", cache:"no-store",
      headers:json ? {Accept:"application/json", "X-Requested-With":"JSONHttpRequest"} : {}
    });
  } catch {
    signal.throwIfAborted();
    throw problem("connect",url.hostname);
  }
  if (response.status === 403 || response.status === 429) throw problem("access",url.hostname);
  if (!response.ok) throw problem("http",url.hostname,response.status);
  if (new URL(response.url).origin !== url.origin) throw problem("redirected");
  const legacy=url.hostname==="online-fix.me" && /charset\s*=\s*["']?(windows-1251|cp1251)\b/i.test(response.headers.get("content-type") || "");
  const text = await readLimited(response.body,undefined,legacy?"windows-1251":"utf-8");
  if (looksBlocked(text)) throw problem("verifyGame");
  return text;
}

async function pasteLinks(url, signal) {
  const key = url.hash.slice(1).replace(/^-/,"");
  const endpoint = new URL(url);
  endpoint.hash = "";
  const raw = await getText(endpoint, signal, true);
  let payload;
  try {payload = JSON.parse(raw);} catch {throw problem("badList");}
  const plain = await decryptPaste(payload,key);
  return {items:listFromText(plain),mirrors:mirrorsFromText(plain)};
}

export async function addMirrorPaste(raw,items,signal,provider) {
  if (!Object.hasOwn(mirrorNames,provider)) throw problem("unknownHost");
  const url = sourceURL(raw);
  const label = mirrorNames[provider];
  if (url.hostname !== PASTE) throw problem("pasteOnly",label);
  const {mirrors} = await pasteLinks(url,signal);
  signal.throwIfAborted();
  if (![...mirrors.values()].some(record=>record[provider])) throw problem("noneInList",label);
  const matches = attachMirrors(items,mirrors,provider);
  if (!matches) throw problem("wrongNames");
  return matches;
}

// Only add absent volumes belonging to the same exact archive family.
// A matching number by itself could refer to a different release.
function volume(name) {
  const match = /^(.*[._ -]part[._ -]?)(\d{1,5})(\.(?:rar|7z|zip))$/i.exec(name.normalize("NFC"));
  if (!match || Number(match[2]) === 0) return;
  const family = match[1] + "\0" + match[3];
  return {family,id:family + "\0" + Number(match[2])};
}

export function mergeVolumes(primary,mirrors) {
  const items = [...primary];
  const names = new Set(items.map(item=>item.name.normalize("NFC")));
  const volumes = [...names].map(volume).filter(Boolean);
  const families = new Set(volumes.map(v=>v.family));
  const numbers = new Set(volumes.map(v=>v.id));
  for (const provider of ["filekeeper","datanodes"]) {
    for (const part of standaloneItems(mirrors,provider)) {
      if (names.has(part.name)) continue;
      const candidate = volume(part.name);
      if (primary.length && !families.has(candidate?.family)) continue;
      if (candidate && numbers.has(candidate.id)) continue;
      if (candidate) numbers.add(candidate.id);
      names.add(part.name);
      items.push(part);
    }
  }
  attachMirrors(items,mirrors);
  return combine(items);
}

export async function extract(url,signal,onStatus,liveHTML,automatic=true) {
  if (url.hostname === FF) {
    const part = candidate(url.href);
    return {title:part.name,items:[part],warning:""};
  }
  const game = gameURL(url);
  let title = msg("list","FuckingFast"), items = [], pastes = [url.href];
  let mirrors = new Map(), mirrorPastes = [], listFailure, failedHost, meta,fitGirlTorrent,reviewLinks=[];
  if (game) {
    onStatus(msg("reading"));
    ({title,meta,items,pastes,mirrors,mirrorPastes,fitGirlTorrent,reviewLinks} = parseGame(liveHTML || await getText(url,signal),url));
  }
  // Prefer complete URLs from the article. Decrypt supplementary lists locally.
  // A FitGirl article can include the same list three times inline and
  // link to the three paste copies. Skip those requests only when all
  // three hosts independently enumerate exactly the same complete set.
  const identicalLists=game && url.hostname===FG && items.length>1 &&
    pastes.length===1 && mirrorPastes.length===2 && new Set(mirrorPastes.map(([,key])=>key)).size===2 &&
    items.length===mirrors.size && !gaps(items).length &&
    new Set(items.map(item=>item.name.normalize("NFC"))).size===items.length &&
    items.every(item=>{
      const entry=mirrors.get(item.name.normalize("NFC"));
      return entry?.filekeeper && entry.datanodes;
    });
  const jobs = identicalLists ? [] : pastes.map(paste=>[paste,null]);
  if (game && automatic && !identicalLists) jobs.push(...mirrorPastes);
  for (const [paste,provider] of jobs) {
    signal.throwIfAborted();
    onStatus(provider ? msg("readMirror",mirrorNames[provider]) : msg("readList"));
    try {
      const parsed = await pasteLinks(new URL(paste),signal);
      signal.throwIfAborted();
      if (!provider) items = combine(items.concat(parsed.items));
      for (const [name,record] of parsed.mirrors) {
        const entry = mirrors.get(name) || {};
        for (const [key,href] of Object.entries(record)) {
          if (!provider || provider === key) entry[key] ??= href;
        }
        mirrors.set(name,entry);
      }
    } catch (error) {
      signal.throwIfAborted();
      if (!game) throw error;
      // A broken list must not prevent trying the other hosts.
      if (!listFailure && (!provider || ![...mirrors.values()].some(m=>m[provider]))) {
        listFailure=error;
        failedHost=mirrorNames[provider] || "FuckingFast";
      }
    }
  }
  if (!game && !items.length) {
    items = mergeVolumes([],mirrors);
    if (items.length) title = msg("list",mirrorNames[items[0].onlyMirror]);
  } else if (game && automatic) {
    items = mergeVolumes(items,mirrors);
  } else {
    attachMirrors(items,mirrors);
  }
  if (!items.length && !reviewLinks.length) throw listFailure || problem(game && url.hostname!==FG?"siteRestricted":"noFiles");
  const missing = gaps(items);
  const warnings = [];
  if(reviewLinks.length && !items.length) warnings.push(msg("reviewOnly"));
  if (listFailure) warnings.push(listFailure.detail ? msg("sourceListFailure",failedHost,listFailure.detail) : msg("readFail"));
  if (missing.length) warnings.push(msg("gaps",missing.join(", ") + (missing.length === 10 ? "…" : "")));
  return {title,meta,items,fitGirlTorrent,reviewLinks,mirrorPastes,warnings,listFailure:!!listFailure,
    onlyMirrorFailure:!!listFailure && failedHost!=="FuckingFast" && items.length>0 && items.every(i=>!i.onlyMirror),
    warning:warnings.length ? {toString:()=>warnings.join(" ")} : ""};
}
