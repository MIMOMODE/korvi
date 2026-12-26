import {login,logout,addPackage,packages,measure,accountPermission} from "./myjd.js";
import {problem,textFor} from "./i18n.js";

const alarm="korvi-transfer-check";
const done=t=>["downloadDone","untracked"].includes(t.state);

// All API work is performed by the extension worker. Public views contain
// display data only. A collector response is never treated as byte progress.
export function createMonitor(getSettings){
  let session,transfers=[],lastPoll=0,problemKey="",polling,connecting=false;

  const view=()=>({devices:session?.devices || [],selected:session?.selected || "",
    transfers,problemKey});
  async function notify(kind,key,title,id){
    const settings=getSettings();
    if(!settings[kind] || !chrome.notifications?.create) return;
    try {
      await chrome.notifications.create(kind+"-"+id,{
        type:"basic",iconUrl:chrome.runtime.getURL("assets/icons/icon128.png"),
        title:textFor(settings.language,key),message:title.slice(0,150),silent:true
      });
    } catch { /* OS notifications may be disabled. */ }
  }

  async function sync(){
    await chrome.storage.session.set({monitor:view()});
    if(!chrome.alarms) return;
    if(session && transfers.some(t=>!done(t))) {
      if(!await chrome.alarms.get(alarm)) await chrome.alarms.create(alarm,{periodInMinutes:0.5});
    } else await chrome.alarms.clear(alarm);
  }

  async function init(){
    const stored=await chrome.storage.session.get(["myJD","monitor"]);
    session=stored.myJD;
    if(session && !await accountPermission()){
      session=null;
      await chrome.storage.session.remove(["myJD","monitor"]);
      return;
    }
    transfers=stored.monitor?.transfers || [];
    problemKey=stored.monitor?.problemKey || "";
    if(session || transfers.length) await sync();
  }

  async function poll(force=false){
    if(polling) return polling;
    if(!session?.selected || !transfers.some(t=>!done(t)) || (!force && Date.now()-lastPoll<4000)) return;
    lastPoll=Date.now();
    const source=session;
    polling=(async()=>{
      try {
        const rows=await packages(source);
        if(session!==source) return;
        problemKey="";
        transfers=transfers.map(t=>{
          if(done(t)) return t;
          const next=measure(t,rows);
          if(!t.started && next.started){
            void notify("notifyStart",next.state==="downloadDone"?"downloadDone":"startedJD",t.title,t.marker);
          }
          if(next.state==="waiting" && Date.now()-t.time>3600000) next.state="untracked";
          return next;
        });
      } catch(error) {
        if(session!==source) return;
        if(error.code==="accountPermission"){
          session=null;transfers=[];
          await chrome.storage.session.remove("myJD");
          problemKey=error.code;
        }else problemKey=error.code==="apiLogin" ? "apiLogin" : "apiOffline";
      }
      await sync();
    })().finally(()=>{polling=null;});
    return polling;
  }

  async function account(action){
    if(connecting) throw problem("busy");
    connecting=true;
    try {
      if(action.type==="connect"){
        const next=await login(action.email,action.password);
        const old=session;
        session=next;
        if(old && next.devices.some(d=>d.id===old.selected)) session.selected=old.selected;
        if(old?.selected!==session.selected) transfers=[];
        if(old) void logout(old);
      } else if(action.type==="device") {
        if(!session?.devices.some(d=>d.id===action.device)) throw problem("noDevice");
        if(session.selected!==action.device) transfers=[];
        session={...session,selected:action.device};
      } else {
        const old=session;
        session=null;
        transfers=[];
        if(old) void logout(old);
      }
      problemKey="";
      await chrome.storage.session.set({myJD:session});
      await sync();
      return view();
    } finally {connecting=false;}
  }

  async function submit(job,links,checkpoint) {
    if(!session?.selected) throw problem("apiLogin");
    const source=session;
    const title=job.title.replace(/[<>:"/\\|?*\x00-\x1f]/g," ").trim().slice(0,90);
    const marker="KORVI-"+crypto.randomUUID().slice(0,12);
    const item={id:job.id,marker,title,state:"waiting",time:Date.now()};
    await checkpoint();
    // A timeout after the POST might still have created the package. Observe
    // the unique marker in that case, but never resubmit the links.
    transfers=[item,...transfers.filter(t=>!done(t)),...transfers.filter(done).slice(0,12)];
    await sync();
    try {
      await addPackage(source,links,marker+" "+title);
    } catch(error) {
      if(error.code==="apiLogin") throw error;
      throw problem("jdUnknown");
    } finally {
      setTimeout(()=>poll(true).catch(()=>{}),1800);
    }
  }
  return {init,account,view,poll,submit,notify,alarm};
}
