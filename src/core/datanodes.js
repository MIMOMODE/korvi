import {parseMarkup} from "./markup.js";
import {msg,problem,t} from "./i18n.js";
import {requestLocation} from "./redirect.js";
import {mirrorURL} from "./links.js";
import {readLimited} from "./privatebin.js";
import {signedFileKeeperURL} from "./filekeeper.js";
import {validName} from "./capture.js";

const base = "https://datanodes.to";
export const importWindow = 15*60*1000;
// DataNodes can hand a verified free download to a numbered tunnel.
// Only accept a single signed payload, never a generic proxy URL.
const tunnelHost = /^tunnel[0-9]{1,4}\.dlproxy\.uk$/;
const archive=/\.(?:zip|rar|7z|tar|gz|bz2|xz|zst|bin|iso|dat|[0-9]{3})$/i;

// DataNodes also serves named archives on HTTPS port 8443. Never open
// arbitrary custom ports, or allow the host label alone to authorize one.
export function namedDataNode(raw){
  try{
    const u=new URL(raw);
    if(!/^https:\/\/node[0-9]{1,4}\.datanodes\.to(?::8443)?$/.test(u.origin) ||
       raw!==u.href || u.username || u.password || /[?#\\]/.test(raw))return null;
    const path=/^\/d\/[a-z0-9_-]{72}\/([^/]+)$/i.exec(u.pathname);
    if(!path)return null;
    const name=decodeURIComponent(path[1]).normalize("NFC");
    return validName(name) && archive.test(name) ? name : null;
  }catch{return null;}
}

// A paste is one selection. Never silently drop a malformed or duplicate
// line, or interpret an arbitrary URL as a direct download.
export function dataNodesSelection(raw) {
  if(typeof raw!=="string" || !raw.trim() || raw.length>65536)throw problem("dnListFormat");
  const names=new Set(),codes=new Set();
  const urls=raw.trim().split(/\s+/);
  if(urls.length>3000)throw problem("managerInvalidBatch");
  return urls.map(value=>{
    const match=/^https:\/\/datanodes\.to\/([a-z0-9_-]{4,80})\/([^/?#\\]+)$/i.exec(value);
    if(!match || value.length>2048 || /^(download|login|premium|account|pages|verify|captcha)$/i.test(match[1]))
      throw problem("dnListFormat");
    let name;
    try{name=decodeURIComponent(match[2]).normalize("NFC");}catch{throw problem("dnListFormat");}
    if(!validName(name) || !archive.test(name))throw problem("managerFileType");
    const mirrors={datanodes:value};
    const page=mirrorURL({name,mirrors},"datanodes");
    if(!page)throw problem("dnListFormat");
    const key=name.toLowerCase();
    if(names.has(key) || codes.has(match[1]))throw problem("managerDuplicate");
    names.add(key);
    codes.add(match[1]);
    return {id:page,name,page,mirrors:{datanodes:page},type:"Jeu",onlyMirror:"datanodes",
      checked:true,preferred:true,state:"mirror"};
  });
}
function signedTunnel(u,raw) {
  return /^\/download\/[A-Za-z0-9_-]{32,4096}={0,2}$/.test(u.pathname) &&
    /^\?sig=[A-Za-z0-9_-]{16,256}={0,2}$/.test(u.search) && raw===u.href && !raw.includes("#");
}

export function beginDataNodesImport(item,now=Date.now()) {
  if (!mirrorURL(item,"datanodes")) throw problem("dnMismatch");
  // Returning to the host tab must not exclude an already started download.
  if (!Number.isSafeInteger(item.dnStarted) || item.dnStarted<=now-importWindow || item.dnStarted>now)
    item.dnStarted=now;
}
// The host can bind its landing page to this file and browser session.
// These addresses are never archive URLs or durable job properties.
export function dataNodesEndpoint(value) {
  return typeof value==="string" &&
    /^https:\/\/datanodes\.to\/download(?:\?f=[A-Za-z0-9_=-]{1,128})?$/.test(value);
}

// Only accept an ordinary download link identified by the host. Do not
// submit verification forms, evaluate remote scripts or fetch an archive.
export function inspectDataNodes(html,item) {
  const doc = parseMarkup(html);
  doc.querySelectorAll("script,style,template,noscript").forEach(e=>e.remove());
  const text = doc.textContent.replace(/\s+/g," ");
  if (/this server is in maintenance mode|ce serveur est en maintenance/i.test(text)) return {issue:"dnMaintenance"};
  if (/file (?:not found|has been (?:deleted|removed))|fichier introuvable/i.test(text)) return {issue:"dnMissing"};
  const page = mirrorURL(item,"datanodes");
  if (!page) return {issue:"dnMismatch"};
  // The site also puts an unrelated fname outside the free-download form.
  // Keep the file ID and filename together, and reject ambiguous forms.
  const forms=[...doc.querySelectorAll("form")].filter(form=>form.querySelector('input[name="id"]'));
  if (forms.length>1) return {issue:"dnMismatch"};
  const fields=forms[0] || doc;
  const codes=fields.querySelectorAll('input[name="id"]');
  const names=fields.querySelectorAll('input[name="fname"]');
  if (codes.length>1 || names.length>1) return {issue:"dnMismatch"};
  const code=codes[0]?.value;
  const name=names[0]?.value;
  const expected = item.name.normalize("NFC");
  if ((codes.length && code !== new URL(page).pathname.split("/")[1]) ||
      (names.length && name?.normalize("NFC") !== expected) ||
      (forms.length && !names.length && doc.querySelector('input[name="fname"]'))) return {issue:"dnMismatch"};
  if (doc.querySelector('[name*="captcha"],.cf-turnstile,.g-recaptcha,input[type=password]')) return {issue:"dnVerify"};
  for (const anchor of doc.querySelectorAll("a[download][href]")) {
    if (anchor.getAttribute("download").normalize("NFC") !== expected) continue;
    const direct = authorizedLocation(anchor.getAttribute("href"),item);
    if (direct) return {direct};
  }
  return {issue:"dnVerify"};
}

export function dataNodesStatus(html,item) {
  return t(inspectDataNodes(html,item).issue || "ready");
}

export function authorizedLocation(raw,item) {
  const direct = dataNodesDirect(raw);
  if (!direct || !mirrorURL(item,"datanodes")) return null;
  const url = new URL(direct);
  if (tunnelHost.test(url.hostname)) return direct;
  let last;
  try {last = decodeURIComponent(url.pathname.split("/").pop()).normalize("NFC");} catch {return null;}
  if (last === item.name.normalize("NFC")) return direct;
  if (/\.(?:rar|zip|7z|bin|exe|\d{3})$/i.test(last)) return null;
  if (/^\/d\/[\w-]{5,}$/i.test(url.pathname) && /\.datanodes\.(?:to|net)$/i.test(url.hostname)) return direct;
  if (/^\/f\/[\w-]+$/i.test(url.pathname) && url.searchParams.get("sig")) return direct;
  return null;
}

// A restricted batch must not inherit a previously resolved link from a
// different host, including the edge links accepted in mixed mode.
export function dataNodesOnlyReady(item) {
  return item.provider==="datanodes" && eligibleVolume(item) && !signedFileKeeperURL(item.direct) &&
    !!authorizedLocation(item.direct,item);
}

export function eligibleVolume(item) {
  return !item.external && !item.torrent && !item.alternates?.length && !!mirrorURL(item,"datanodes");
}

export async function resolveDataNodes(item,signal) {
  const page = mirrorURL(item,"datanodes");
  if (!page) return {issue:"dnMismatch"};
  try {
    return await navigator.locks.request("datanodes-download",{signal},async()=>{
      const options = {credentials:"include",referrerPolicy:"no-referrer",cache:"no-store",
        signal:AbortSignal.any([signal,AbortSignal.timeout(18000)])};
      let url = page;
      // Follow only the host's own fixed or per-file download page, once.
      // A direct redirect is only useful if it comes from this exact request.
      for (let step=0;step<2;step++) {
        const {response:res,location} = await requestLocation(url,options);
        if (res.type === "opaqueredirect") {
          if (!location || /[\s\\]/.test(location)) return {issue:"dnVerify"};
          const target = new URL(location,url).href;
          if (step === 0 && dataNodesEndpoint(target)) {
            url = target;
            continue;
          }
          const direct = authorizedLocation(target,item);
          return direct ? {direct} : {issue:"dnVerify"};
        }
        if (res.ok && res.url === url && res.headers.get("content-type")?.includes("text/html")) {
          return inspectDataNodes(await readLimited(res.body,1800000),item);
        }
        await res.body?.cancel();
        if (res.status === 429) return {issue:"dnLimit"};
        if ([404,410].includes(res.status)) return {issue:"dnMissing"};
        return {issue:[401,403].includes(res.status) ? "dnVerify" : "dnConnect"};
      }
    });
  } catch {
    signal.throwIfAborted();
    return {issue:"dnConnect"};
  }
}

export async function recoverDataNodes(items,signal,update,onStatus,resolve=resolveDataNodes) {
  let recovered = 0, paused;
  for (const item of items) {
    signal.throwIfAborted();
    if (item.direct || item.checked === false || !mirrorURL(item,"datanodes")) continue;
    if (paused) {
      item.dnIssue = paused;
      update(item);
      continue;
    }
    onStatus(msg("dnCheck",item.name));
    const result = await resolve(item,signal);
    signal.throwIfAborted();
    const direct = authorizedLocation(result.direct,item);
    if (direct) {
      Object.assign(item,{direct,provider:"datanodes",state:"ready",status:undefined,stage:undefined,
        mirrorError:"",mirrorIssue:undefined,dnIssue:""});
      recovered++;
    } else {
      item.dnIssue = result.issue || "dnVerify";
      if (["dnLimit","dnVerify","dnConnect"].includes(item.dnIssue)) paused = item.dnIssue;
    }
    update(item);
  }
  return recovered;
}

export function dataNodesDirect(raw) {
  if (typeof raw !== "string" || !raw || raw.length > 8192 || /[\s\\]/.test(raw)) return null;
  try {
    const u = new URL(raw);
    if (u.protocol !== "https:" || u.username || u.password || u.hash) return null;
    if (u.port) return u.port==="8443" && namedDataNode(raw) ? u.href : null;
    if (tunnelHost.test(u.hostname)) return signedTunnel(u,raw) ? u.href : null;
    if (!/^(?:[a-z0-9-]+\.)+datanodes\.(?:to|net)$/i.test(u.hostname)) return signedFileKeeperURL(raw);
    if (u.pathname === "/" || /^\/(?:download|login|premium|captcha|verify)(?:\/|$)/i.test(u.pathname)) return null;
    return u.href;
  } catch {return null;}
}

function filePattern(name) {
  const escape = text=>text.replace(/[.*+?^$()|[\]{}\\]/g,"\\$&");
  const dot = name.lastIndexOf(".");
  if (dot <= 0) return escape(name);
  // Chrome numbers duplicate filenames immediately before the final extension.
  // Keep every character of the volume number and the original extension.
  return escape(name.slice(0,dot))+"( \\([1-9][0-9]{0,4}\\))?"+escape(name.slice(dot));
}

export function dataNodesQuery(name,started){
  return {filenameRegex:"(^|[\\\\/])"+filePattern(name)+"$",
    startedAfter:new Date(started-1).toISOString(),limit:5,orderBy:["-startTime"]};
}

export function matchDownload(item,record) {
  const page = mirrorURL(item,"datanodes");
  const start = Date.parse(record?.startTime);
  if (!page || !Number.isSafeInteger(item.dnStarted) || item.dnStarted<=0 || !Number.isFinite(start) ||
      start<item.dnStarted || start>item.dnStarted+importWindow || start>Date.now()+1000) return null;
  if (!["in_progress","complete"].includes(record.state) || record.error || record.byExtensionId ||
      record.incognito || (record.state==="complete" && record.exists===false) ||
      (record.danger && !["safe","deepScannedSafe"].includes(record.danger)) ||
      /^(?:text\/html|application\/(?:xhtml\+xml|json|x-msdownload|javascript))\b/i.test(record.mime)) return null;
  if (typeof record.filename!=="string") return null;
  const basename = record.filename.split(/[\\/]/).pop().normalize("NFC");
  if (!new RegExp("^"+filePattern(item.name.normalize("NFC"))+"$").test(basename)) return null;
  // Firefox may expose the final destination in url alone. Never fall back
  // to the original URL when the browser reports an invalid final one.
  const final = authorizedLocation(record.finalUrl ?? record.url,item);
  if (!final) return null;
  const host = new URL(final).hostname;
  if ((host.endsWith(".fetchio.cc") || tunnelHost.test(host)) &&
      record.url!==page && record.referrer!==page && record.referrer!==base+"/" &&
      !dataNodesEndpoint(record.url) && !dataNodesEndpoint(record.referrer)) return null;
  return final;
}

// Request the optional permission directly from the popup click. Send only
// the original click time to the worker, never a URL supplied by the popup.
export async function requestDataNodesImport(item) {
  if (!item.dnStarted || !mirrorURL(item,"datanodes")) throw problem("dnVerify");
  if (!await chrome.permissions.request({permissions:["downloads"]}).catch(()=>false)) throw problem("denied");
  return item.dnStarted;
}

export async function importDataNodes(item,started) {
  const now = Date.now();
  if (!Number.isSafeInteger(started) || started!==item?.dnStarted || started>now ||
      started<now-importWindow || !mirrorURL(item,"datanodes")) throw problem("dnVerify");
  if (!await chrome.permissions.contains({permissions:["downloads"]})) throw problem("denied");
  const query = dataNodesQuery(item.name,item.dnStarted);
  // Chrome may report the transfer before its final filename is assigned.
  for (const delay of [0,250,750]) {
    if (delay) await new Promise(done=>setTimeout(done,delay));
    if (started!==item.dnStarted || Date.now()-started>importWindow) throw problem("dnVerify");
    const records=await chrome.downloads.search(query).catch(()=>[]);
    for (const record of records) {
      const direct = matchDownload(item,record);
      if (direct) return direct;
    }
  }
  throw problem("noDownload");
}
