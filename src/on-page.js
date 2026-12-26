// Registered only after a browser permission grant. One dock follows the
// selected player in this frame. The site cannot supply a download command.
(()=>{
  if(location.protocol!=="https:" || chrome.extension?.inIncognitoContext || globalThis.__korviPlayer)return;
  const youtube=/^(?:(?:www|m)\.)?youtube(?:-nocookie)?\.com$/.test(location.hostname);
  const life=new AbortController(),signal=life.signal;
  const listen=(node,name,fn)=>node.addEventListener(name,fn,{capture:true,passive:true,signal});
  const copies={
    en:{save:"Download with Korvi",hide:"Minimize Korvi",show:"Show download options",busy:"Sending to Korvi…",
      queued:"Added to Korvi Manager",review:"Finish setup in Korvi Manager.",error:"Open Korvi and check your Manager connection.",
      drm:"Protected media. Use the player’s own offline option.",live:"Live streams are unsupported.",
      source:"This player has no public HTTPS media link.",changed:"Playback changed. Choose the format again."},
    fr:{save:"Télécharger avec Korvi",hide:"Réduire Korvi",show:"Afficher les formats",busy:"Envoi à Korvi…",
      queued:"Ajouté à Korvi Manager",review:"Termine la configuration dans Korvi Manager.",error:"Ouvre Korvi et vérifie la connexion au gestionnaire.",
      drm:"Média protégé. Utilise l’option hors ligne du lecteur.",live:"Les directs ne sont pas pris en charge.",
      source:"Ce lecteur ne fournit aucun lien HTTPS public.",changed:"La lecture a changé. Choisis à nouveau le format."},
    ar:{save:"التنزيل باستخدام Korvi",hide:"تصغير Korvi",show:"عرض الصيغ",busy:"جارٍ الإرسال إلى Korvi…",
      queued:"أُضيف إلى Korvi Manager",review:"أكمل الإعداد في Korvi Manager.",error:"افتح Korvi وتحقّق من الاتصال بالمدير.",
      drm:"المحتوى محمي. استخدم خيار التنزيل الخاص بالمشغّل.",live:"البث المباشر غير مدعوم.",
      source:"لا يوفّر هذا المشغّل رابط HTTPS عامًا.",changed:"تغيّر المحتوى. اختر الصيغة مرة أخرى."}
  };
  let words=copies.en,configured=false,enabled=false,loading=false,rtl=false;
  let dock,root,bar,note,mark,close,mp4,mp3,notice,active,preferred,selection,pending,frame,compact=false;
  const visible=new Set(),encrypted=new WeakSet(),added=new Set();
  const seen=new WeakSet(),starts=new WeakMap();
  const playerState=new MutationObserver(()=>schedule());
  const watch=new IntersectionObserver(entries=>{
    for(const {target,isIntersecting} of entries){
      if(isIntersecting)visible.add(target);
      else{
        visible.delete(target);
        if(target===preferred)preferred=null;
        if(!target.isConnected){watch.unobserve(target);seen.delete(target);}
      }
    }
    // Keep observing visible players when an ad temporarily hides the dock.
    // Rebuild only when the set changes, never on a timer or a document mutation.
    playerState.disconnect();
    if(youtube)for(const player of visible){
      const container=player.closest("#movie_player,#shorts-player,.html5-video-player");
      if(container)playerState.observe(container,{attributes:true,attributeFilter:["class","hidden"]});
      const root=player.closest("ytd-watch-flexy,ytd-reel-video-renderer,ytm-reel-video-renderer");
      if(root)playerState.observe(root,{attributes:true,attributeFilter:["video-id","is-active","hidden"]});
    }
    schedule();
  });
  const size=new ResizeObserver(()=>schedule());
  const changed=new MutationObserver(()=>schedule());
  function discover(player){
    if(!(player instanceof HTMLMediaElement) || seen.has(player))return;
    seen.add(player);
    watch.observe(player);
    if(player.getRootNode()!==document){
      for(const name of mediaEvents)listen(player,name,mediaEvent);
    }
  }
  function mediaEvent(event){
    const player=event.target;
    if(!(player instanceof HTMLMediaElement))return;
    discover(player);
    if(event.type==="loadstart")starts.set(player,performance.now());
    if(event.type==="encrypted")encrypted.add(player);
    if(event.type==="emptied"){encrypted.delete(player);starts.delete(player);}
    if(event.type==="play" || event.type==="playing")preferred=player;
    schedule();
  }
  function point(event){
    if(event.target===dock)return;
    for(const node of event.composedPath()){
      if(node instanceof HTMLMediaElement){discover(node);preferred=node;schedule();return;}
      if(node.shadowRoot && !seen.has(node)){
        seen.add(node);
        node.shadowRoot.querySelectorAll("video,audio").forEach(discover);
      }
    }
    // Many sites put a controls layer above the actual video.
    if(event.type==="pointerover" && visible.size>1){
      for(const player of visible){
        const box=player.getBoundingClientRect();
        if(event.clientX>=box.left && event.clientX<=box.right && event.clientY>=box.top && event.clientY<=box.bottom){
          if(preferred!==player){preferred=player;schedule();}
          return;
        }
      }
    }
  }
  function youTubeSource(player){
    const page=new URL(location.href);
    const watch=page.pathname==="/watch",shorts=page.pathname.startsWith("/shorts/");
    if(page.hostname.endsWith("-nocookie.com") && !page.pathname.startsWith("/embed/"))return;
    const ids=page.searchParams.getAll("v");
    const id=watch && ids.length===1?ids[0]:!ids.length && /^\/(?:embed|shorts)\/([\w-]{11})\/?$/.exec(page.pathname)?.[1];
    if(!id || !/^[\w-]{11}$/.test(id))return;
    const box=player.closest("#movie_player,#shorts-player,.html5-video-player");
    if(!box || box.matches(".ad-showing,.ad-interrupting,.ytp-error,.ytp-unavailable") ||
       box.querySelector("video.html5-main-video") && !player.matches(".html5-main-video"))return;
    const area=shorts?player.closest("ytd-reel-video-renderer[is-active],ytm-reel-video-renderer[is-active]"):
      player.closest("ytd-watch-flexy,ytm-watch");
    if(shorts && !area)return;
    const current=area?.getAttribute("video-id");
    if(current && current!==id)return;
    const linked=box.querySelector("a.ytp-title-link[href]");
    if(linked){
      let linkedId;
      try{linkedId=new URL(linked.href).searchParams.get("v");}catch{return;}
      if(linkedId && linkedId!==id)return;
    }
    if(box.matches(".ytp-live"))return {issue:"live"};
    if(!Number.isFinite(player.duration) || player.duration<=0)return;
    const heading=area?.querySelector(shorts?"h2,.ytShortsVideoTitleViewModelShortsVideoTitle":"#title h1,h1");
    const title=heading?.textContent?.trim() || linked?.textContent?.trim() || document.title.replace(/^\(\d+\)\s*|\s*[-–]\s*YouTube\s*$/gi,"");
    return {kind:"youtube",source:"https://www.youtube.com/watch?v="+id,title:title.slice(0,400)};
  }
  // A blob URL belongs to this tab. Never send it. Some players publish
  // one explicit playlist. Otherwise consult resource timing only on a
  // trusted click, with one player and one manifest near its load event.
  function playlistFor(player,sources){
    const candidates=new Set();
    function consider(raw){
      if(!raw)return;
      try{
        const url=new URL(raw,document.baseURI);
        if(url.protocol==="https:" && /\.(m3u8|mpd)$/i.test(url.pathname)){url.hash="";candidates.add(url.href);}
      }catch{}
    }
    for(const child of sources)consider(child.src);
    const names=["data-manifest","data-hls","data-dash","data-mpd","data-src","data-playlist"];
    for(const node of [player,player.parentElement]){
      if(!node || node!==player && node.querySelectorAll("audio,video").length!==1)continue;
      for(const name of names)consider(node.getAttribute(name));
    }
    if(candidates.size)return candidates.size===1?[...candidates][0]:null;
    const start=starts.get(player);
    if(start==null || player.getRootNode()!==document || document.querySelectorAll("video,audio").length!==1)return;
    for(const resource of performance.getEntriesByType("resource")){
      if(resource.startTime<start-4000 || resource.startTime>start+8000 ||
          !["xmlhttprequest","fetch","video","audio"].includes(resource.initiatorType))continue;
      consider(resource.name);
      if(candidates.size>1)return;
    }
    return [...candidates][0];
  }
  function identify(player,resolve=false){
    if(player.mediaKeys || encrypted.has(player))return {issue:"drm"};
    if(player.duration===Infinity)return {issue:"live"};
    if(youtube)return youTubeSource(player);
    const sources=[...player.querySelectorAll("source[src]")];
    let raw=player.currentSrc || player.src || (sources.length===1?sources[0].src:"");
    if(raw.startsWith("blob:")){
      if(!resolve)return {issue:"source",blob:raw};
      raw=playlistFor(player,sources);
      if(!raw)return {issue:"source"};
    }
    if(!raw && !player.srcObject)return;
    if(!raw || raw.length>8192 || !raw.startsWith("https://"))return {issue:"source"};
    let url;
    try{url=new URL(raw);}catch{return {issue:"source"};}
    if(url.username || url.password || url.port || !url.hostname.includes(".") ||
       /(?:^|\.)(?:googlevideo|youtube|youtube-nocookie)\.com$/i.test(url.hostname))return {issue:"source"};
    const type=(sources.find(s=>s.src===raw)?.type || player.getAttribute("type") || "").toLowerCase();
    const kind=/\.m3u8$/i.test(url.pathname) || type.includes("mpegurl")?"hls":
      /\.mpd$/i.test(url.pathname) || type.includes("dash+xml")?"dash":"file";
    url.hash="";
    const title=player.getAttribute("aria-label") || player.title ||
      player.closest("figure")?.querySelector("figcaption")?.textContent?.trim() || document.title;
    return {kind,source:url.href,title:title.slice(0,400)};
  }
  function boxFor(player){
    if(!player?.isConnected || player.closest("[hidden],[inert],.ad-showing,.ad-interrupting,[data-ad-playing=true]") ||
       player.checkVisibility?.({opacityProperty:true,visibilityProperty:true})===false)return;
    const r=player.getBoundingClientRect();
    if(r.width<70 || r.height<20 || r.bottom<20 || r.top>innerHeight-20 || r.right<70 || r.left>innerWidth-70)return;
    return r;
  }
  function schedule(){
    if(!frame && !signal.aborted && !document.hidden && (active || visible.size))frame=requestAnimationFrame(draw);
  }
  function inside(container,node){
    while(node){
      if(container.contains(node))return true;
      node=node.getRootNode().host;
    }
    return false;
  }
  function draw(){
    frame=0;
    if(!configured){if(!loading)configure();return;}
    if(!enabled || document.hidden || signal.aborted)return;
    let next,bounds,info,score=0;
    let full=document.fullscreenElement;
    while(full?.shadowRoot?.fullscreenElement)full=full.shadowRoot.fullscreenElement;
    for(const player of visible){
      if(full && (!inside(full,player) || full instanceof HTMLMediaElement))continue;
      const rect=boxFor(player);
      if(!rect)continue;
      const rank=(player===preferred?8:0)+(!player.paused?4:0)+(active===player?2:0)+1;
      if(rank<=score)continue;
      const entry=identify(player);
      if(entry){next=player;bounds=rect;info=entry;score=rank;}
    }
    if(!next){
      if(dock)dock.remove();
      size.disconnect();changed.disconnect();active=null;selection=null;
      return;
    }
    if(!dock)build();
    if(active!==next){
      active=next;
      size.disconnect();size.observe(next);
      changed.disconnect();
      changed.observe(next,{attributes:true,attributeFilter:["src","hidden"],childList:true,subtree:true});
    }
    if(selection?.source!==info.source || selection?.issue!==info.issue || selection?.blob!==info.blob){
      added.clear();message("");
    }
    selection=info;
    const parent=full?.shadowRoot || full || document.documentElement;
    if(dock.parentNode!==parent)parent.append(dock);
    const small=bounds.height<100;
    bar.classList.toggle("narrow",bounds.width<224);
    const width=bar.offsetWidth,height=bar.offsetHeight;
    const x=Math.min(innerWidth-width-4,Math.max(4,bounds.right-width-(small?0:10)));
    const y=small?(bounds.top>height+8?bounds.top-height-4:bounds.bottom+4):Math.max(6,bounds.top+10);
    if(y+height>innerHeight || x<0 || (!small && y+height>bounds.bottom)){dock.remove();return;}
    dock.style.setProperty("left",Math.round(x)+"px","important");
    dock.style.setProperty("top",Math.round(y)+"px","important");
    note.classList.toggle("above",y>innerHeight-116 || small && y<bounds.top);
    note.style.maxWidth=Math.max(116,Math.min(292,x+width-4))+"px";
    buttons();
  }
  function buttons(){
    for(const [format,b] of [["mp4",mp4],["mp3",mp3]]){
      const busy=pending?.player===active && pending?.format===format;
      b.setAttribute("aria-busy",String(busy));
      b.disabled=!!pending || added.has(format);
      b.classList.toggle("added",added.has(format));
    }
  }
  function message(text,error=false){
    clearTimeout(notice);
    note.hidden=!text;
    note.textContent=text;
    note.classList.toggle("error",error);
    if(text && !pending)notice=setTimeout(()=>{note.hidden=true;},error?6200:3500);
  }
  function matches(input){
    if(!pending || input.format!==pending.format || input.kind!==pending.kind || input.source!==pending.source ||
       !enabled || document.hidden || !boxFor(pending.player) || !pending.player.isConnected)return false;
    if(pending.blob && pending.blob!==(pending.player.currentSrc || pending.player.src))return false;
    const now=identify(pending.player,true);
    return now?.source===input.source && now.kind===input.kind;
  }
  async function send(event,format){
    event.stopPropagation();
    if(!event.isTrusted || pending || !active || document.hidden || !boxFor(active) || added.has(format))return;
    if(event.detail>0 && dock.getRootNode().elementFromPoint(event.clientX,event.clientY)!==dock)return;
    const {blob}=selection;
    const current=identify(active,true);
    if(current?.issue){message(words[current.issue],true);return;}
    if(!current || (blob?blob!==(active.currentSrc || active.src):
       current.source!==selection?.source || current.kind!==selection.kind)){
      schedule();message(words.changed,true);return;
    }
    const payload={type:"pageMedia",format,...current};
    pending={...payload,player:active,blob};
    buttons();message(words.busy);
    let result;
    try{result=await chrome.runtime.sendMessage(payload);}catch{}
    pending=null;
    if(signal.aborted)return;
    if(blob?selection?.blob===blob:selection?.source===current.source){
      if(result?.ok && result.data==="committed"){added.add(format);message(words.queued);}
      else if(result?.ok && result.data==="review")message(words.review);
      else message(typeof result?.detail==="string"?result.detail:words.error,true);
    }
    buttons();
  }
  function build(){
    dock=document.createElement("div");
    dock.dataset.korviPlayer="";
    dock.style.cssText="all:initial!important;position:fixed!important;display:block!important;z-index:2147483647!important;width:max-content!important;height:auto!important;pointer-events:none!important";
    root=dock.attachShadow({mode:"closed"});
    const style=document.createElement("style");
    style.textContent=styles;
    root.append(style);
    bar=document.createElement("div");bar.className="dock";bar.setAttribute("role","group");
    root.append(bar);
    function item(path,text,action){
      const b=document.createElement("button");
      b.type="button";
      const svg=document.createElementNS("http://www.w3.org/2000/svg","svg");
      svg.setAttribute("viewBox","0 0 24 24");
      svg.setAttribute("aria-hidden","true");
      const line=document.createElementNS(svg.namespaceURI,"path");
      line.setAttribute("d",path);
      svg.append(line);
      b.append(svg,text);bar.append(b);
      b.addEventListener("click",event=>{
        event.stopPropagation();
        if(event.isTrusted)action(event);
      });
      return b;
    }
    function toggle(){
      compact=!compact;
      bar.classList.toggle("compact",compact);
      note.hidden=true;
      labels();schedule();
    }
    mark=item("M4 19 8 5h3l-1 5 6-5h4l-7 7 5 7h-4l-5-6-2 6Z","",toggle);
    mark.className="mark";
    mp4=item("M3 7a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2ZM16 10l5-3v10l-5-3","MP4",e=>send(e,"mp4"));
    mp3=item("M3 10v4m4-8v12m5-15v18m5-14v10m4-7v4","MP3",e=>send(e,"mp3"));
    close=item("m6 6 12 12m0-12L6 18","",toggle);
    close.className="close";
    note=document.createElement("div");note.className="note";note.setAttribute("role","status");note.hidden=true;
    root.append(note);
    for(const name of ["pointerdown","pointerup","mousedown","mouseup","dblclick","keydown","keyup","touchstart"])
      root.addEventListener(name,e=>{e.stopPropagation();if(name==="keydown" && e.key==="Escape" && !compact)toggle();});
    labels();
  }
  function labels(){
    if(!dock)return;
    bar.setAttribute("aria-label",words.save);
    note.dir=bar.dir=rtl?"rtl":"ltr";
    for(const [b,text] of [[mark,compact?words.show:words.hide],[close,words.hide],[mp4,words.save+" · MP4"],[mp3,words.save+" · MP3"]]){
      b.title=text;b.setAttribute("aria-label",text);
    }
  }
  async function configure(){
    loading=true;
    let result;
    try{result=await chrome.runtime.sendMessage({type:"pageMediaInit"});}catch{}
    loading=false;
    if(signal.aborted)return;
    if(!result?.ok){cleanup();return;}
    configured=true;
    words=copies[result.data.language] || copies.en;
    rtl=result.data.language==="ar";
    enabled=!youtube || result.data.youtube;
    if(!enabled)dock?.remove();
    labels();schedule();
  }
  function cleanup(){
    life.abort();cancelAnimationFrame(frame);clearTimeout(notice);
    watch.disconnect();size.disconnect();changed.disconnect();playerState.disconnect();
    visible.clear();dock?.remove();
    chrome.runtime.onMessage.removeListener(control);
    delete globalThis.__korviPlayer;
  }
  function control(action,sender,reply){
    if(sender.id!==chrome.runtime.id)return;
    if(action.type==="pageMediaValidate"){reply(matches(action));return;}
    if(action.type==="pageMediaDisable")cleanup();
    if(action.type==="pageMediaRefresh" && !loading && (configured || visible.size))void configure();
  }
  const styles=`
    .dock,.note{box-sizing:border-box;color:#f5f7ff;font:600 12px/1.4 "Segoe UI",system-ui,sans-serif;letter-spacing:normal;pointer-events:auto;
      border:1px solid #a4b5fd55;border-radius:11px;background:#11182df2;box-shadow:0 2px 10px #05092055}
    .dock{display:flex;align-items:center;gap:3px;padding:4px;opacity:.84;transition:opacity .16s}
    .dock:is(:hover,:focus-within){opacity:1}
    button{position:relative;display:flex;align-items:center;gap:5px;padding:0 9px;height:28px;justify-content:center;min-width:0;
      font:inherit;font-variant-numeric:tabular-nums;cursor:pointer;border:0;border-radius:7px;color:inherit;background:#283555;
      transition:background .15s,color .15s,transform .15s}
    button:enabled:hover{background:#4b5df0}
    button:enabled:active{transform:scale(.94)}
    button:focus-visible{outline:2px solid #b3d3ff;outline-offset:1px}
    button:disabled{color:#b2bdda;cursor:wait}
    button.added{color:#5de0ca;cursor:default}
    svg{width:15px;height:15px;fill:none;stroke:currentColor;stroke-linecap:round;stroke-linejoin:round;stroke-width:2}
    .mark{width:28px;padding:0;background:linear-gradient(135deg,#244ae9,#8051f5);margin-inline-end:1px}
    .mark svg{fill:white;stroke:none;width:24px;height:24px}
    .close{width:21px;background:transparent;color:#c2cdeb;padding:0}
    .compact button:not(.mark),.narrow button:not(.mark,.close) svg{display:none}
    .narrow button:not(.mark,.close){padding:0 5px}
    .note{position:absolute;top:calc(100% + 5px);right:0;width:max-content;overflow-wrap:anywhere;font-size:12px;font-weight:500;
      padding:8px 10px;border-radius:8px;color:#a0f6e5;pointer-events:none}
    .note.above{bottom:calc(100% + 5px);top:auto}
    .note.error{color:#ffce94}
    button[aria-busy=true]::after{content:"";position:absolute;inset:-1px;border-radius:inherit;border:2px solid #8ea4ff;animation:wait 1s ease infinite alternate}
    @keyframes wait{to{opacity:.15}}
    @media(prefers-reduced-motion:reduce){*,button,.dock,button[aria-busy=true]::after{animation:none;transition:none;transform:none}}
  `;
  globalThis.__korviPlayer=true;
  chrome.runtime.onMessage.addListener(control);
  const mediaEvents=["loadstart","loadedmetadata","durationchange","encrypted","emptied","playing","play","pause","error"];
  for(const name of mediaEvents)listen(document,name,mediaEvent);
  for(const name of ["visibilitychange","fullscreenchange","yt-navigate-finish","yt-page-data-updated","scroll"])listen(document,name,schedule);
  for(const name of ["pointerover","focusin"])listen(document,name,point);
  listen(window,"resize",schedule);
  listen(window,"pageshow",schedule);
  document.querySelectorAll("video,audio").forEach(discover);
})();
