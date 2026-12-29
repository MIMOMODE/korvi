import {externalLink} from "./sources.js";
import {msg,problem} from "./i18n.js";
import {directURL,mirrorNames,mirrorURL} from "./links.js";

import {signedFileKeeperURL} from "./filekeeper.js";
import {dataNodesDirect,dataNodesOnlyReady} from "./datanodes.js";

// Les liens déjà résolus sont prioritaires, quel que soit le miroir choisi.
export function outputLink(item,mode) {
  if(mode==="dnOnly")return dataNodesOnlyReady(item)?item.direct:mirrorURL(item,"datanodes");
  if(item.external) return externalLink(item.direct,item.torrent) || null;
  if (mode === "page") return item.onlyMirror ? mirrorURL(item,item.onlyMirror) : item.page;
  if (item.direct) {
    if (item.provider === "filekeeper" && mirrorURL(item,"filekeeper")) return signedFileKeeperURL(item.direct);
    if (item.provider === "datanodes" && mirrorURL(item,"datanodes")) return dataNodesDirect(item.direct);
    return directURL(item.direct);
  }
  if (Object.hasOwn(mirrorNames,mode) && ["missing","failed","network","redirect","mirror","blocked","limited","waiting"].includes(item.state)) {
    return mirrorURL(item,mode);
  }
  return null;
}

export const directReady=item=>!!item.direct && !!outputLink(item,"direct");

export function fileLabel(item){
  const name=typeof item.name==="string"?item.name.trim():"";
  if(!name || /(?:https?:\/\/|magnet:\?)/i.test(name))return msg("managerMissingName");
  return name.length>96?name.slice(0,45)+"…"+name.slice(-50):name;
}

export function missingLinks(items){
  const missing=items.filter(item=>!directReady(item));
  return missing.length?problem("firstMissing",missing.length,fileLabel(missing[0])):problem("jdMissing");
}

export function exportText(items,mode,{forJDownloader=false}={}) {
  if (!items.length) throw problem("choose");
  return items.map(item=>{
    const link = outputLink(item,mode);
    if(item.external && link){
      if(item.torrent && forJDownloader) throw problem("torrentOnly");
      return forJDownloader?"directhttp://"+link:link;
    }
    if (!link) throw missingLinks(items);
    // Signed URLs often end in a token, with no file extension. Tell
    // LinkGrabber to use DirectHTTP, leaving host pages and TXT exports intact.
    if (mode !== "page" && item.direct) return forJDownloader ? "directhttp://" + link : link;
    if (mode === "page" && item.onlyMirror) return link;
    if (!item.direct && Object.hasOwn(mirrorNames,mode)) return link;
    const url = new URL(link);
    if (!directURL(link) && (mode !== "page" || url.origin !== "https://fuckingfast.co" ||
        url.username || url.password || !/^\/(?:f\/)?[\w-]{4,80}\/?$/.test(url.pathname))) {
      throw problem("invalidLink");
    }
    return url.href;
  }).join("\r\n");
}

// Only complete, explicitly enabled batches may go to the local collector.
export function completeBatch(items,warning) {
  if (warning || !items.length || items.some(item=>!item.checked)) return false;
  const links = items.map(item=>outputLink(item,"direct"));
  return links.every(Boolean) && new Set(links).size === items.length;
}

const base = "http://127.0.0.1:9666/flash/";
const options = {redirect:"error",credentials:"omit",cache:"no-store",referrerPolicy:"no-referrer"};

export async function checkJDownloader(signal) {
  const timeout = AbortSignal.timeout(3500);
  let ready;
  try {
    const response = await fetch(base,{...options,signal:signal ? AbortSignal.any([signal,timeout]) : timeout});
    ready = response.ok && /^\s*JDownloader\s*$/i.test(await response.text());
  } catch {
    signal?.throwIfAborted();
    throw problem("jdOffline");
  }
  if (!ready) throw problem("jdUnexpected");
}

export async function sendToJD(text,{signal,waitForRetry,onPosting}={}) {
  // Only the read-only probe can be repeated. A lost POST response does
  // not mean the collector failed to receive the links.
  while (true) {
    signal?.throwIfAborted();
    try {
      await checkJDownloader(signal);
      break;
    } catch (error) {
      if (error.code !== "jdOffline" || !waitForRetry) throw error;
      await waitForRetry();
    }
  }
  signal?.throwIfAborted();
  await onPosting?.();
  signal?.throwIfAborted();
  let response, status;
  try {
    response = await fetch(base+"add", {
      // Click’n’Load applies auto-confirm and auto-start to this batch only.
      ...options,method:"POST",body:new URLSearchParams({urls:text,autostart:"true"}),
      signal:AbortSignal.timeout(60000)
    });
    status = (await response.text()).trim();
  } catch {
    throw problem("jdUnknown");
  }
  // Desktop JDownloader can acknowledge /flash/add with an empty 204.
  if (response.status === 204) return;
  if (!response.ok || !/^(?:success|ok|true|1)\b/i.test(status)) {
    throw problem("jdFailed");
  }
}
