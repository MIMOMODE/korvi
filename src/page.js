// Isolated world, supported game articles only. Do not accept URLs,
// options or synthetic clicks from the page.
(()=>{
  if (!["fitgirl-repacks.site","dodi-repacks.site","online-fix.me"].includes(location.hostname) || window!==top) return;
  if (location.hostname!=="online-fix.me" && !/^\/[\w%-]+\/?$/.test(location.pathname) && !(location.pathname==="/" && /^\?p=\d+$/.test(location.search))) return;
  const articles=document.querySelectorAll(location.hostname==="online-fix.me"?'[itemprop="articleBody"]':"article .entry-content");
  if(articles.length!==1) return;
  const article=articles[0];
  const hasHost=[...article.querySelectorAll("a[href]")].some(a=>
    a.protocol==="magnet:" || /\.torrent$/i.test(a.pathname) ||
    /^(?:fuckingfast\.co|datanodes\.to|filekeeper\.net)$/.test(a.hostname) ||
    (a.hostname==="paste.fitgirl-repacks.site" && /fucking\s*fast|file\s*keeper|data\s*nodes/i.test(
      [a.textContent,a.title,a.closest("li")?.textContent || a.parentElement?.textContent].join(" ")))) ||
    /https?:\/\/fuckingfast\.co\//i.test(article.textContent);
  if(!hasHost && location.hostname==="fitgirl-repacks.site")return;
  const id="korvi-download-control";
  const old=article.querySelector("#"+id+"[data-korvi]");
  if (old) old.remove();
  const host=document.createElement("div");
  host.id=id;
  host.dataset.korvi="1";
  host.style.cssText="display:block;clear:both;margin:14px 0";
  const root=host.attachShadow({mode:"closed"});
  const style=document.createElement("style");
  style.textContent=
    "button{display:inline-flex;align-items:center;gap:10px;padding:11px 16px;border:0;border-radius:9px;background:#344fe0;color:white;font:600 14px/1.45 'Segoe UI',sans-serif;box-shadow:0 3px 9px #152da826;cursor:pointer}" +
    "button{transition:background .18s,transform .18s,box-shadow .18s}button:active{transform:scale(.97)}button[data-working] svg{animation:pulse 1.2s ease-in-out infinite}@keyframes pulse{50%{transform:translateY(3px);opacity:.5}}@media(prefers-reduced-motion:reduce){button,button[data-working] svg{animation:none;transition:none;transform:none}}button:hover{background:#243bbc}button:focus-visible{outline:3px solid #719dfd;outline-offset:3px}button:disabled{opacity:.75;cursor:progress}svg{width:18px;height:18px}";
  const button=document.createElement("button");
  button.type="button";
  const svg=document.createElementNS("http://www.w3.org/2000/svg","svg");
  svg.setAttribute("viewBox","0 0 20 20");
  const path=document.createElementNS(svg.namespaceURI,"path");
  path.setAttribute("d","M9 1h2v10l4-4 1.5 1.5L10 15 3.5 8.5 5 7l4 4ZM2 16h16v2H2Z");
  path.setAttribute("fill","currentColor");
  svg.append(path);
  const caption=document.createElement("span");
  button.append(svg,caption);
  root.append(style,button);
  const anchor=[...article.querySelectorAll("h2,h3,h4")].find(h=>/download mirrors|direct links/i.test(h.textContent));
  if(anchor) anchor.after(host);
  else article.prepend(host);
  const copy={
    en:["Download with Korvi","Extracting… View progress","Open Korvi","Reload this page","Add to Korvi queue","Queued · View progress"],
    fr:["Télécharger avec Korvi","Extraction… Voir la progression","Ouvrir Korvi","Actualise cette page","Ajouter à la file Korvi","Dans la file · Voir"],
    ar:["التنزيل باستخدام Korvi","جارٍ الاستخراج… عرض التقدم","فتح Korvi","أعد تحميل الصفحة","إضافة إلى طابور Korvi","في الطابور · عرض"]
  };
  let lang="en",timer;
  async function refresh(type="pageStatus"){
    clearTimeout(timer);
    try {
      const result=await chrome.runtime.sendMessage({type});
      if(!result?.ok) {
        if(result?.detail?.key==="queueFull"){
          caption.textContent={en:"Queue full · Remove a game",fr:"File pleine · Retire un jeu",ar:"الطابور ممتلئ · أزل لعبة"}[lang];
          return;
        }
        host.remove();
        return;
      }
      const {language,busy,phase,submitted,queued}=result.data;
      lang=language;
      button.dir=lang==="ar"?"rtl":"ltr";
      button.toggleAttribute("data-working",busy && !!phase);
      caption.textContent=copy[lang][queued ? 5 : busy ? (phase ? 1 : 4) : submitted || phase==="choosing" ? 2 : 0];
      if((busy || queued) && host.isConnected) timer=setTimeout(refresh,2500);
    } catch {caption.textContent=copy[lang][3];button.disabled=true;}
  }
  button.addEventListener("click",async event=>{
    if(!event.isTrusted || button.disabled) return;
    button.disabled=true;
    await refresh("pageStart");
    button.disabled=false;
  });
  window.addEventListener("focus",()=>{if(host.isConnected)refresh();});
  refresh();
})();
