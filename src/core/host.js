import {parseMarkup} from "./markup.js";
import {directURL} from "./links.js";

// Cette fonction peut aussi s’exécuter dans l’onglet de vérification ouvert par
// l’utilisateur. Elle ne dépend d’aucune variable extérieure dans ce contexte.
async function requestPart(page, inTab, externalSignal, exactTab = false) {
  const base = "https://fuckingfast.co";
  const source = new URL(page);
  const id = source.pathname.match(/^\/(?:f\/)?([a-z0-9_-]{4,80})\/?$/i)?.[1];
  if (source.origin !== base || !id || source.username || source.password) return {state:"failed"};
  if (inTab && location.origin !== base) return {state:"blocked"};
  source.hash = "";
  const signal = externalSignal ? AbortSignal.any([externalSignal,AbortSignal.timeout(22000)]) : AbortSignal.timeout(22000);
  const options = {signal,credentials:"include",cache:"no-store",redirect:"manual"};
  const blocked = {state:"blocked"};
  const responseError = (r,stage) => {
    if (r.type === "opaqueredirect") return {state:"redirect"};
    if (r.status === 401 || r.status === 403 || r.headers.get("cf-mitigated") === "challenge") return blocked;
    if (r.status === 429 || (r.status === 503 && r.headers.get("Retry-After"))) {
      const raw=r.headers.get("Retry-After")?.trim();
      const seconds=raw && (/^\d+$/.test(raw)?Number(raw):Math.ceil((Date.parse(raw)-Date.now())/1000));
      return {state:"limited",stage,status:r.status,retryAfter:Number.isFinite(seconds)?seconds:null};
    }
    if (!r.ok) {
      const unavailable = r.status === 404 || r.status === 410;
      const state = unavailable && stage === "page" ? "missing" : "failed";
      return {state,stage,status:r.status};
    }
  };
  async function bodyOf(r) {
    if (r.headers.get("content-disposition")?.includes("attachment") ||
        !/text\/|json|javascript/i.test(r.headers.get("content-type") || "") ||
        Number(r.headers.get("content-length")) > 1800000) {
      await r.body?.cancel();
      return "";
    }
    if (!r.body) return "";
    const reader = r.body.getReader(), decoder = new TextDecoder();
    let size = 0, text = "";
    for (;;) {
      const {value,done} = await reader.read();
      if (done) break;
      size += value.length;
      if (size > 1800000) {await reader.cancel(); return "";}
      text += decoder.decode(value,{stream:true});
    }
    return text + decoder.decode();
  }
  const challenge = html => /<title[^>]*>\s*(?:just a moment|attention required|un instant|security verification)|cf-chl-|captcha verification failed|verify you are human/i.test(html);
  const legacy = html => html.replaceAll("\\/","/").replaceAll("&amp;","&")
    .match(/https:\/\/(?:[a-z0-9-]+\.)*fuckingfast\.co\/dl\/[^"'\s<>\\\x60)]+/i)?.[0];
  const samePart = path => path.match(/^\/(?:f\/)?([\w-]+)\/?$/)?.[1] === id;
  const here = inTab && samePart(location.pathname);
  if (exactTab && !here) return {state:"changed"};
  let root, html;
  if (here) {
    source.href = location.href;
    source.hash = "";
    root = document;
    html = document.documentElement.outerHTML;
  } else {
    // Pour la fiche HTML seulement, laisser le navigateur suivre la vraie
    // redirection. Le POST de téléchargement reste en mode manuel.
    const res = await fetch(source,{...options,redirect:"follow",mode:inTab ? "same-origin" : "cors"});
    const error = responseError(res,"page");
    if (error) return error;
    if (res.url) {
      const final = new URL(res.url);
      if (final.origin !== base || !samePart(final.pathname)) {
        await res.body?.cancel();
        return {state:"redirect"};
      }
      source.href = final.href;
      source.hash = "";
    }
    if (res.headers.get("HX-Redirect")) return {link:res.headers.get("HX-Redirect")};
    html = await bodyOf(res);
    if (inTab) {
      const template=document.createElement('template');
      template.innerHTML=html;
      root=template.content;
    } else {
      root=parseMarkup(html);
    }
  }
  if (challenge(html)) return blocked;
  const old = legacy(html);
  if (old) return {link:old};

  // Seule l’action de téléchargement de cette partie est autorisée.
  const endpoint = base + "/f/" + id + "/go";
  const control = [...root.querySelectorAll("[hx-post],[data-hx-post],form[action]")].find(el=>{
    const action = el.getAttribute("hx-post") || el.getAttribute("data-hx-post") || el.getAttribute("action");
    try {return new URL(action, source).href === endpoint;} catch {return false;}
  });
  // Une traduction ou un modèle d’erreur dans le JS de la page ne dit
  // rien sur la disponibilité du fichier qui a son propre bouton actif.
  if (!control) {
    const content = root.querySelector("main") || root.body || root;
    const copy = content.cloneNode(true);
    copy.querySelectorAll("script,style,template,noscript,[hidden],[aria-hidden=true]").forEach(el=>el.remove());
    if (/\bfile (?:not found|has been (?:removed|deleted)|does not exist)\b/i.test(copy.textContent)) {
      return {state:"missing",stage:"page"};
    }
  }
  const form = control?.closest("form");
  const values = new URLSearchParams();
  if (form) {
    for (const input of form.querySelectorAll('input[type="hidden"][name]')) {
      if (!input.disabled && input.value) values.append(input.name,input.value);
    }
  }
  if (/cf-turnstile|g-recaptcha|h-captcha/i.test(html) &&
      ![...values.keys()].some(name=>/turnstile|captcha/i.test(name))) return blocked;
  if (!control && !html.includes("/f/" + id + "/go") && !/fuckingfast/i.test(html)) return {state:"failed"};
  const r = await fetch(endpoint, {
    ...options, method:"POST", body:values,
    headers:{"HX-Request":"true","HX-Current-URL":source.href}
  });
  const error = responseError(r,"action");
  if (error) return error;
  const redirect = r.headers.get("HX-Redirect");
  if (redirect) return {link:redirect};
  const body = await bodyOf(r);
  if (challenge(body)) return blocked;
  return {link:legacy(body)};
}

function partId(address) {
  try {
    const u = new URL(address);
    if (u.origin !== "https://fuckingfast.co" || u.username || u.password) return;
    return u.pathname.match(/^\/(?:f\/)?([\w-]{4,80})\/?$/)?.[1];
  } catch {return;}
}

// Une seule recherche par passage, y compris quand la page a été ouverte
// par le lien du fichier, un clic du milieu ou un copier-coller.
async function openParts(queue) {
  const matching = new Map();
  if (!globalThis.chrome?.tabs?.query) return matching;
  const wanted = new Set(queue.map(item=>partId(item.page)).filter(Boolean));
  try {
    const tabs = await chrome.tabs.query({url:"https://fuckingfast.co/*",currentWindow:true});
    for (const tab of tabs) {
      const id = partId(tab.url);
      if (!wanted.has(id) || tab.status !== "complete" || tab.discarded || tab.pendingUrl) continue;
      if (!matching.has(id) || (tab.lastAccessed || 0) > (matching.get(id).lastAccessed || 0)) matching.set(id,tab);
    }
  } catch { /* La lecture HTTPS reste disponible. */ }
  return matching;
}

export async function resolvePart(item,signal,tabId,matchingTab) {
  signal.throwIfAborted();
  if (matchingTab !== undefined) {
    try {
      const [execution] = await chrome.scripting.executeScript({
        target:{tabId:matchingTab},func:requestPart,args:[item.page,true,null,true]
      });
      signal.throwIfAborted();
      const result = execution?.result;
      const direct = directURL(result?.link);
      if (direct) return {state:"ready",direct};
      if (result?.state && result.state !== "changed") {
        return {state:result.state,stage:result.stage,status:result.status,retryAfter:result.retryAfter};
      }
    } catch {
      signal.throwIfAborted();
      // Un onglet peut être fermé entre la recherche et la lecture.
    }
    if (tabId === matchingTab) tabId = undefined;
  }
  try {
    let result;
    if (tabId !== undefined) {
      const tab = await chrome.tabs.get(tabId);
      if (tab.status !== "complete" || !tab.url?.startsWith("https://fuckingfast.co/")) return {state:"blocked"};
      const [execution] = await chrome.scripting.executeScript({
        target:{tabId}, func:requestPart, args:[item.page,true]
      });
      result = execution?.result;
    } else {
      result = await requestPart(item.page,false,signal);
    }
    signal.throwIfAborted();
    const direct = directURL(result?.link);
    if (direct) return {state:"ready",direct};
    return {state:result?.state || "failed",stage:result?.stage,status:result?.status,retryAfter:result?.retryAfter};
  } catch {
    signal.throwIfAborted();
    return {state:tabId === undefined ? "network" : "blocked"};
  }
}

function pause(ms,signal) {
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

export async function resolveBatch(items,signal,update,tabId,onCooldown=()=>{}) {
  const queue = items.filter(item=>!item.direct && !item.onlyMirror && !item.external);
  const firstPass = queue.length;
  if (!firstPass) return;
  let open = await openParts(queue);
  let failures=0,backedOff=false,waitedForHost=false;
  const wait=async seconds=>{
    onCooldown(seconds);
    try {await pause(seconds*1000,signal);}
    finally {onCooldown(0);}
  };
  for (let i = 0; i < queue.length; i++) {
    signal.throwIfAborted();
    if (i > 0) await pause(i === firstPass ? 1400 : 400,signal);
    if (i === firstPass) open = await openParts(queue.slice(i));
    signal.throwIfAborted();
    const item = queue[i];
    item.stage = item.status = item.retryAfter = undefined;
    item.mirrorError = item.dnIssue = "";
    item.mirrorIssue = undefined;
    item.state = i >= firstPass ? "retrying" : "loading";
    update(item);
    try {
      const result = await resolvePart(item,signal,tabId,open.get(partId(item.page))?.id);
      signal.throwIfAborted();
      if(result.direct)delete item.provider;
      Object.assign(item,result);
    } finally {
      if (item.state === "loading" || item.state === "retrying") item.state = "waiting";
      update(item);
    }
    if(item.state==="blocked")return item;
    if(item.state==="limited"){
      // Stop on challenges or indefinite limits. A bulk job may wait once
      // for a short, explicit Retry-After without touching other links.
      if(firstPass<2 || waitedForHost || !(item.retryAfter>0 && item.retryAfter<=60))return item;
      waitedForHost=true;
      await wait(item.retryAfter);
      i--;
      continue;
    }
    // Retry only the failed part. Three transient failures used to leave
    // every subsequent volume unchecked, even after a short outage.
    const transient=item.status===408 || item.status>=500 || item.state==="network";
    if(i<firstPass && (item.status===404 || transient))queue.push(item);
    failures=["failed","network","redirect"].includes(item.state)?failures+1:0;
    if(failures>=3){
      if(!transient || backedOff || i+1===queue.length)return item;
      backedOff=true;
      await wait(5);
      failures=0;
    }
  }
}
