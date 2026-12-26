// MyJDownloader's encrypted connection-server protocol. Never persist an
// email, password or long-lived login secret. Only session keys leave login().
import {problem} from "./i18n.js";

const endpoint="https://api.jdownloader.org";
const encoder=new TextEncoder(), decoder=new TextDecoder("utf-8",{fatal:true});
const utf8=text=>encoder.encode(text);
const hex=bytes=>Array.from(bytes,b=>b.toString(16).padStart(2,"0")).join("");
const fromHex=value=>Uint8Array.from(value.match(/../g),b=>parseInt(b,16));
const digest=async data=>new Uint8Array(await crypto.subtle.digest("SHA-256",data));
const options={cache:"no-store",credentials:"omit",referrerPolicy:"no-referrer",redirect:"error"};
let last=0;
function requestId(){
  last=Math.max(Date.now(),last+1);
  return last;
}

function base64(bytes) {
  let binary="";
  for(let i=0;i<bytes.length;i+=8192) binary+=String.fromCharCode(...bytes.subarray(i,i+8192));
  return btoa(binary);
}

async function crypt(token,bytes,operation){
  const key=await crypto.subtle.importKey("raw",token.slice(16),"AES-CBC",false,[operation]);
  return new Uint8Array(await crypto.subtle[operation]({name:"AES-CBC",iv:token.slice(0,16)},key,bytes));
}

// Only the optional remote MyJDownloader account uses identity data.
// Check consent on every call, including sessions restored after revocation.
export async function accountPermission(prompt=false,api=globalThis.browser){
  if(!api?.runtime?.getManifest?.().browser_specific_settings?.gecko?.data_collection_permissions)return true;
  const required=["personallyIdentifyingInfo","authenticationInfo"];
  try{
    if(prompt)return await api.permissions.request({data_collection:required});
    const granted=(await api.permissions.getAll()).data_collection;
    return required.every(key=>granted?.includes(key));
  }catch{return false;}
}

async function request(path,key,rid,init={}) {
  if(!await accountPermission())throw problem("accountPermission");
  try {
    const res=await fetch(endpoint+path,{...options,...init,signal:AbortSignal.timeout(18000)});
    if(res.status===403 || res.status===401) throw problem("apiLogin");
    if(!res.ok || Number(res.headers.get("content-length"))>8_000_000) throw problem("apiOffline");
    const body=(await res.text()).trim();
    if(body.length>8_000_000) throw problem("apiOffline");
    const payload=Uint8Array.from(atob(body),c=>c.charCodeAt(0));
    const reply=JSON.parse(decoder.decode(await crypt(key,payload,"decrypt")));
    if(reply.rid!==rid || reply.error) throw problem("apiOffline");
    return reply;
  } catch(error) {
    throw error.detail ? error : problem("apiOffline");
  }
}

async function signed(path,params,token) {
  const rid=requestId();
  const query=Object.entries({...params,rid}).map(([k,v])=>k+"="+encodeURIComponent(v)).join("&");
  const key=await crypto.subtle.importKey("raw",token,{name:"HMAC",hash:"SHA-256"},false,["sign"]);
  const url=path+"?"+query;
  const mac=await crypto.subtle.sign("HMAC",key,utf8(url));
  return request(url+"&signature="+hex(new Uint8Array(mac)),token,rid);
}

export async function login(email,password) {
  const account=email.trim().toLowerCase();
  if(!account.includes("@") || !password) throw problem("apiLogin");
  const loginKey=await digest(utf8(account+password+"server"));
  const deviceKey=await digest(utf8(account+password+"device"));
  const {sessiontoken}=await signed("/my/connect",{email:account,appkey:"Korvi"},loginKey);
  if(!/^(?:[0-9a-f]{2}){16,128}$/i.test(sessiontoken)) throw problem("apiLogin");
  const derive=async key=>hex(await digest(Uint8Array.from([...key,...fromHex(sessiontoken)])));
  const session={sessiontoken,server:await derive(loginKey),device:await derive(deviceKey)};
  const {list}=await signed("/my/listdevices",{sessiontoken},fromHex(session.server));
  session.devices=(Array.isArray(list)?list:[]).filter(d=>/^[a-z0-9_-]{1,160}$/i.test(d.id))
    .map(d=>({id:String(d.id),name:String(d.name || d.id).slice(0,96)}));
  if(!session.devices.length){
    await logout(session);
    throw problem("noDevice");
  }
  if(session.devices.length===1) session.selected=session.devices[0].id;
  return session;
}

export async function logout(session){
  if(session) await signed("/my/disconnect",{sessiontoken:session.sessiontoken},fromHex(session.server)).catch(()=>{});
}

async function deviceCall(session,path,query) {
  if(!session?.devices.some(d=>d.id===session.selected)) throw problem("apiLogin");
  const rid=requestId(), token=fromHex(session.device);
  const payload={apiVer:1,url:path,params:[JSON.stringify(query)],rid};
  const body=base64(await crypt(token,utf8(JSON.stringify(payload)),"encrypt"));
  const result=await request("/t_"+session.sessiontoken+"_"+session.selected+path,token,rid,{
    method:"POST",headers:{"Content-Type":"application/aesjson-jd; charset=utf-8"},body
  });
  return result.data;
}

export async function addPackage(session,links,packageName){
  const result=await deviceCall(session,"/linkgrabberv2/addLinks",{
    links,packageName,autostart:true,overwritePackagizerRules:true,priority:"DEFAULT"
  });
  if(result===false || result==null) throw problem("jdUnknown");
}

export async function packages(session){
  const data=await deviceCall(session,"/downloadsV2/queryPackages",{
    startAt:0,maxResults:-1,bytesLoaded:true,bytesTotal:true,speed:true,eta:true,finished:true,running:true
  });
  if(!Array.isArray(data)) throw problem("apiOffline");
  return data;
}

// Only accept an unambiguous package carrying this submission's unique ID.
export function measure(record,rows) {
  const matches=rows.filter(r=>typeof r.name==="string" && r.name.includes(record.marker));
  if(matches.length!==1) return {...record,state:"waiting",speed:0,eta:null};
  const row=matches[0];
  const loaded=Math.max(0,Number(row.bytesLoaded)||0);
  const total=Math.max(0,Number(row.bytesTotal)||0);
  const speed=Math.max(0,Number(row.speed)||0);
  const state=row.finished ? "downloadDone" : row.running || speed ? "downloading" : "idleJD";
  const eta=row.finished ? 0 : state==="downloading" && Number.isSafeInteger(row.eta) && row.eta>=0 ? row.eta : null;
  return {...record,loaded,total,speed,eta,state,started:!!(record.started || speed || loaded || row.finished)};
}
