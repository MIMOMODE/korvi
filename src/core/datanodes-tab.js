import {dataNodesEndpoint,dataNodesOnlyReady,matchDownload,namedDataNode} from "./datanodes.js";
import {mirrorURL} from "./links.js";

// This function runs in the isolated world of the tab opened by the popup.
// Only activate the host's ordinary free controls. Never change their state,
// submit a form directly or interact with verification widgets.
export function followFreeButton(page,name,nonce,expires) {
  if(window!==top || location.origin!=="https://datanodes.to" || Date.now()>=expires)return;
  const expected=new URL(page).pathname.split("/")[1];
  const isDownload=url=>/^https:\/\/datanodes\.to\/download(?:\?f=[A-Za-z0-9_=-]{1,128})?$/.test(url);
  let done=false,asking=false,advanced=false,visibilityTimer;
  let waitUntil=Date.now()+5000;
  function enabled(button){
    return !button.disabled && button.getClientRects().length &&
      !button.matches(':disabled,[formaction],[formtarget],[formmethod],[formnovalidate]') &&
      !button.closest('[hidden],[inert],[aria-hidden="true"],[aria-disabled="true"],[aria-busy="true"],.ad,.advertisement') &&
      button.checkVisibility({opacityProperty:true,visibilityProperty:true}) &&
      getComputedStyle(button).pointerEvents!=="none";
  }
  // The second page displays two lanes, a verification badge and ads.
  // Only the free lane has the host's data-dl-free marker. Its filename
  // is in the accessible span of the heading, not a hidden form field.
  function freeLane(){
    if(Date.now()<waitUntil || !isDownload(location.href))return;
    const panels=document.querySelectorAll(".page-dl");
    if(panels.length!==1)return;
    const panel=panels[0];
    const headings=panel.querySelectorAll("h1.dl-fname");
    if(headings.length!==1)return;
    const heading=headings[0],titles=heading.querySelectorAll(".sr-only");
    // Short filenames may fit in the heading without a separate full label.
    const expectedName=name.normalize("NFC");
    if(titles.length>1 || (titles[0] || heading).textContent.trim().normalize("NFC")!==expectedName ||
       heading.title && heading.title.normalize("NFC")!==expectedName)return;
    const controls=panel.querySelectorAll("button[data-dl-free]");
    if(controls.length!==1)return;
    const button=controls[0];
    if(button.type!=="button" || button.form || button.closest("a,form,.dl-lane-prem,.vbadge") ||
      !button.matches(".dl-slot-lanes .dl-lanes .dl-lane:not(.dl-lane-prem) .dl-lane-act button[data-dl-free]") ||
      !enabled(button))return;
    return {button,step:"download2"};
  }
  function read(){
    if(done || Date.now()>=expires || (location.href!==page && !isDownload(location.href)))return;
    const forms=document.querySelectorAll("form#downloadForm");
    if(!forms.length)return freeLane();
    if(forms.length!==1)return;
    const form=forms[0];
    if(form.method!=="post" || !isDownload(form.action) || (form.target && form.target!=="_self") ||
       form.querySelector('input[type="password"],input[type="file"]'))return;
    const field=key=>{
      const nodes=form.querySelectorAll('input[type="hidden"][name="'+key+'"]');
      return nodes.length===1?nodes[0].value:"";
    };
    if(field("id")!==expected || field("fname").normalize("NFC")!==name.normalize("NFC"))return;
    const step=field("op");
    if(step!=="download1" && step!=="download2")return;
    if(step==="download2" && Date.now()<waitUntil || step==="download1" && advanced)return;
    const selector=step==="download1"?'button#method_free[name="method_free"]':
      'button#downloadbtn,button#downloadBtn,button#downloadButton,button#method_free[name="method_free"]';
    const buttons=form.querySelectorAll(selector);
    if(buttons.length!==1)return;
    const button=buttons[0];
    if(button.form!==form || button.type!=="submit" || !enabled(button))return;
    return {button,step};
  }
  function stop(){
    done=true;
    clearTimeout(delay);
    clearTimeout(limit);
    clearTimeout(visibilityTimer);
    observer.disconnect();
    document.removeEventListener("submit",manual,true);
    document.removeEventListener("click",manual,true);
    window.removeEventListener("pagehide",stop);
  }
  function manual(e){
    if(e.target?.closest?.("button[data-dl-free]"))return stop();
    if(e.target?.closest?.("form#downloadForm") &&
       !advanced &&
       (e.type==="submit" || e.target.closest("button[type=submit],input[type=submit]")))stop();
  }
  async function check(){
    if(asking || done || Date.now()>=expires)return;
    const pending=read();
    if(!pending){
      // A fade or layout transition can end without a DOM mutation.
      // Retry visibility only, never repeat a click or shorten a countdown.
      if(!visibilityTimer && Date.now()>=waitUntil && Date.now()<waitUntil+20000)
        visibilityTimer=setTimeout(()=>{visibilityTimer=undefined;void check();},500);
      return;
    }
    asking=true;
    try{
      const reply=await chrome.runtime.sendMessage({type:"dnStep",nonce,step:pending.step});
      const current=read();
      if(!reply?.ok || reply.data!==true || current?.button!==pending.button || current.step!==pending.step)return stop();
      if(current.step==="download1"){
        // A site update may replace the form without navigating. Keep this
        // observer until pagehide and never advance the same step twice.
        advanced=true;
        asking=false;
        clearTimeout(delay);
        waitUntil=Date.now()+5000;
        delay=setTimeout(check,5000);
      }else stop();
      current.button.click();
    }catch{stop();}
  }
  const observer=new MutationObserver(check);
  let delay=setTimeout(check,5000);
  const limit=setTimeout(stop,Math.min(120000,expires-Date.now()));
  document.addEventListener("submit",manual,true);
  document.addEventListener("click",manual,true);
  window.addEventListener("pagehide",stop);
  observer.observe(document.documentElement,{childList:true,subtree:true,attributes:true,characterData:true,
    attributeFilter:["disabled","class","style","hidden","aria-hidden","aria-disabled","aria-busy","inert","data-dl-free"]});
  void check();
}

// Scope a single watch to the user-selected file and its own browser tab.
export function watchedItem(job,now=Date.now()){
  const watch=job?.watchDN;
  if(!watch || now<watch.at || now>=watch.expires || job.submitted || job.restored)return;
  const item=job.items[watch.index];
  if(item?.checked && (watch.only ? !dataNodesOnlyReady(item) : !item.direct) && item.dnStarted===watch.started &&
      mirrorURL(item,"datanodes")===watch.page)return item;
}

export function watchedTab(job,id,url){
  return watchedItem(job) && id===job.watchDN.tabId &&
    (url===job.watchDN.page || dataNodesEndpoint(url));
}

export async function followDataNodes(job,tab){
  if(!watchedTab(job,tab.id,tab.url) || tab.pendingUrl || tab.incognito)return;
  const {page,index,nonce,expires}=job.watchDN;
  await chrome.scripting.executeScript({target:{tabId:tab.id},func:followFreeButton,
    args:[page,job.items[index].name,nonce,expires]});
}

// A fast archive can finish before Chrome assigns its local name. Only an
// explicit DataNodes batch can claim a fresh, complete, exactly named node
// response. Never search past downloads or infer a name from an opaque token.
function namedResponse(record,item,watch) {
  if(!watch.only || watch.step!==2 || !Number.isSafeInteger(watch.requestedAt) ||
     Date.parse(record.startTime)<watch.requestedAt || !Number.isFinite(Date.parse(record.startTime)) ||
     record.incognito || record.byExtensionId)return false;
  return namedDataNode(record.finalUrl ?? record.url)===item.name.normalize("NFC");
}

export async function receiveDataNodes(job,id){
  const item=watchedItem(job);
  if(!item || !Number.isInteger(id) || !await chrome.permissions.contains({permissions:["downloads"]}))return;
  let [record]=await chrome.downloads.search({id});
  if(record?.id!==id || !["in_progress","complete"].includes(record.state))return;
  // Chrome's download record may contain only a site-wide referrer. In
  // batch mode require the two top-frame grants for this specific volume.
  if(job.watchDN.only && job.watchDN.step!==2 && record.referrer!==job.watchDN.page)return;
  // A reopened tab has its own window. Keep the earlier timestamp on the
  // item for explicit manual import without claiming older files here.
  const expected={...item,dnStarted:job.watchDN.at};
  const direct=matchDownload(expected,record);
  const completed=()=>{
    if(!namedResponse(record,item,job.watchDN))return;
    if(!direct || record.id!==id || record.state!=="complete" || record.exists!==true ||
       !["safe","deepScannedSafe"].includes(record.danger) || record.bytesReceived<=0 ||
       !Number.isSafeInteger(record.bytesReceived) || record.bytesReceived!==record.totalBytes ||
       !dataNodesOnlyReady({...item,direct,provider:"datanodes"}) || matchDownload(expected,record)!==direct)
      return {invalidReceipt:true};
    return {item,direct,pausedHere:false};
  };
  if(record.state==="complete")return completed();
  if(!direct || !watchedItem(job))return;
  if(!record.paused){
    try{await chrome.downloads.pause(id);}
    catch{
      [record]=await chrome.downloads.search({id}).catch(()=>[]);
      if(record?.state==="complete")return completed() || {pauseFailed:true};
      return {pauseFailed:true};
    }
  }
  if(job.watchDN.only && !dataNodesOnlyReady({...item,direct,provider:"datanodes"}))return {wrongHost:true};
  return {item,direct,pausedHere:!record.paused};
}
