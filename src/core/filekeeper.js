import {parseMarkup} from "./markup.js";
import {msg,problem} from "./i18n.js";
import {requestLocation} from "./redirect.js";
import {mirrorURL} from "./links.js";
import {readLimited} from "./privatebin.js";

const endpoint = "https://filekeeper.net/download";

// The free form posts back to its own page. Some sessions use an opaque
// per-file key. Never send the form to an arbitrary redirect target.
export function fileKeeperEndpoint(url) {
  return url === endpoint || /^https:\/\/filekeeper\.net\/download\?f=[A-Za-z0-9_=-]{1,128}$/.test(url);
}

export function signedFileKeeperURL(value) {
  if (typeof value !== "string" || value.length > 8192 || /[\s\\]/.test(value)) return null;
  try {
    const u = new URL(value);
    if (u.protocol !== "https:" || u.username || u.password || u.port || u.hash ||
        !/^edge\d+\.fetchio\.cc$/i.test(u.hostname) || !/^\/f\/[^/]+$/.test(u.pathname) ||
        !u.searchParams.get("sig")) return null;
    return u.href;
  } catch {return null;}
}

function countdown(signal,ms) {
  signal.throwIfAborted();
  return new Promise((resolve,reject)=>{
    const timer = setTimeout(()=>{
      signal.removeEventListener("abort",abort);
      resolve();
    },ms);
    function abort() {
      clearTimeout(timer);
      reject(signal.reason);
    }
    signal.addEventListener("abort",abort,{once:true});
  });
}

function checkStatus(response) {
  if (response.status === 429) throw problem("fkLimit");
  if ([401,403].includes(response.status)) throw problem("fkManual");
  if (!response.ok) throw Object.assign(problem("fkHttp",response.status),{status:response.status});
}

export function readFileKeeperPage(html,item,page) {
  const root = parseMarkup(html);
  if ([...root.querySelectorAll("h1,h2,h3")].some(el=>/file (not found|has been (deleted|removed))/i.test(el.textContent))) {
    throw Object.assign(problem("fkHttp",404),{status:404});
  }
  const form = root.querySelector("#download-countdown");
  const info = form?.dataset;
  if (!info || info.hasCaptcha !== "false" || info.hasPassword !== "false") throw problem("fkManual");
  const expected = new URL(page).pathname.split("/")[1];
  const named = [...root.querySelectorAll("h1,h2,h3")].some(el=>el.textContent.trim().normalize("NFC") === item.name.normalize("NFC"));
  if (info.code !== expected || !named) throw problem("fkMismatch");
  const seconds = Number(info.countdown);
  if (!Number.isInteger(seconds) || seconds < 1 || seconds > 300) throw problem("fkInvalid");
  const body = new URLSearchParams({
    op:"download2",id:info.code,rand:info.rand || "",referer:info.referer || "",
    method_free:info.method || "Free download",down_direct:"1"
  });
  if (info.dlToken) body.set("dl_token",info.dlToken);
  return {seconds,body};
}

async function requestRedirect(action,body,options) {
  const {response,location} = await requestLocation(action,{...options,method:"POST",body});
  if (response.type !== "opaqueredirect") {
    await response.body?.cancel();
    checkStatus(response);
  }
  const url = signedFileKeeperURL(location);
  if (!url) throw problem("fkInvalid");
  return url;
}

export async function resolveFileKeeper(item,signal,onStatus=()=>{}) {
  const page = mirrorURL(item,"filekeeper");
  if (!page) throw problem("fkMissing");
  // La session du site est partagée entre les onglets. Une seule partie
  // est traitée à la fois, y compris pendant le compte à rebours.
  return navigator.locks.request("filekeeper-download",{signal},async()=>{
    const options = {credentials:"include",cache:"no-store",referrerPolicy:"no-referrer",
      signal:AbortSignal.any([signal,AbortSignal.timeout(30000)])};
    const res = await fetch(page,options);
    checkStatus(res);
    if (!fileKeeperEndpoint(res.url) || !res.headers.get("content-type")?.includes("text/html")) {
      await res.body?.cancel();
      throw problem("fkInvalid");
    }
    const html = await readLimited(res.body,1800000);
    const {body,seconds} = readFileKeeperPage(html,item,page);
    onStatus(msg("fkWait",seconds,item.name));
    await countdown(signal,seconds*1000+300);
    options.signal = AbortSignal.any([signal,AbortSignal.timeout(30000)]);
    return requestRedirect(res.url,body,options);
  });
}

export async function recoverFileKeeper(items,signal,update,onStatus,resolve=resolveFileKeeper) {
  const pending = items.filter(i=>!i.direct && i.checked !== false && mirrorURL(i,"filekeeper"));
  let recovered = 0;
  for (const item of pending) {
    signal.throwIfAborted();
    if (item.checked === false || item.direct) continue;
    const state = item.state;
    item.state = "recovering";
    item.mirrorError = "";
    item.mirrorIssue = undefined;
    update(item);
    try {
      const url = await resolve(item,signal,onStatus);
      signal.throwIfAborted();
      const direct = signedFileKeeperURL(url);
      if (!direct) throw problem("fkInvalid");
      Object.assign(item,{direct,provider:"filekeeper",state:"ready",status:undefined,stage:undefined});
      recovered++;
    } catch (error) {
      signal.throwIfAborted();
      item.mirrorIssue = error.detail || msg("fkConnect");
      item.mirrorError = String(item.mirrorIssue);
      // Do not repeat verification or rate-limited requests on this host.
      if (![404,410].includes(error.status)) break;
    } finally {
      if (!item.direct) item.state = state;
      update(item);
    }
  }
  return recovered;
}
