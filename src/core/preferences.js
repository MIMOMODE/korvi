import {completeBatch,directReady} from "./jdownloader.js";
import {gaps} from "./links.js";

// Match only explicit pack markers. The title of the game is never used to
// decide whether a numbered archive volume is necessary.
const aliases={
  en:["english","eng","en"],fr:["french","francais","fra","fre","fr"],
  ar:["arabic","ara","ar"],de:["german","deutsch","deu","ger","de"],
  es:["spanish","spanish latin america","latam","mexican","spa","es"],
  it:["italian","ita","it"],pt:["portuguese","brazilian","brazil","por","pt"],
  ru:["russian","rus","ru"],uk:["ukrainian","ukr","uk"],pl:["polish","pol","pl"],
  ja:["japanese","japan","jpn","jap","jp","ja"],ko:["korean","kor","ko"],
  zh:["chinese","chinese simplified","simplified chinese","traditional chinese","mandarin","chs","cht","zho","zh"],
  tr:["turkish","tur","tr"],nl:["dutch","nld","nl"],cs:["czech","cze","cs"],
  hu:["hungarian","hun","hu"],sv:["swedish","swe","sv"],fi:["finnish","fin","fi"],
  no:["norwegian","nor","no"],da:["danish","dan","da"],el:["greek","gre","el"],
  ro:["romanian","ron","ro"],th:["thai","tha","th"],vi:["vietnamese","vie","vi"],
  hi:["hindi","hin","hi"],id:["indonesian","ind","id"]
};
export const packCodes=Object.keys(aliases);
export const defaults={language:"en",theme:"system",packs:[],extras:true,mirrors:true,auto:false,autoTorrents:true,history:true,notifyExtract:true,notifyStart:true,remote:false,manager:false};
export const active=phase=>["reading","resolving","recovering","jdWait","sending"].includes(phase);
export const chosen=job=>job.items.filter(i=>i.checked);

export function preferences(value={}) {
  const result={...defaults};
  if (["ar","fr","en"].includes(value.language)) result.language=value.language;
  if (["system","light","dark"].includes(value.theme)) result.theme=value.theme;
  for(const key of ["auto","autoTorrents","history","extras","mirrors","notifyExtract","notifyStart","remote","manager"]) {
    if (typeof value[key]==="boolean") result[key]=value[key];
  }
  if (Array.isArray(value.packs)) result.packs=packCodes.filter(code=>value.packs.includes(code));
  return result;
}

export function classify(name) {
  const clean=name.toLowerCase().normalize("NFD").replace(/\p{Mark}/gu,"")
    .replace(/(?:[._ -]part[._ -]?\d+)?\.(?:rar|zip|7z|bin|exe|\d{3})$/i,"")
    .replace(/[^a-z0-9]+/g," ").trim();
  // In standard volume names the text before the site marker is a title.
  const tag=clean.includes("fitgirl repacks site") && !/^fg (selective|optional|dlcs?) /.test(clean)
    ? clean.split("fitgirl repacks site").at(-1).trim() : clean.replace(/ fitgirl repacks site.*$/,"");
  const texturePack=/ (?:hd|4k|high resolution) textures? pack fitgirl repacks site$/.test(clean);
  const optional=texturePack || /(?:^| )optional(?: |$)/.test(tag) ||
    /^(?:fg )?(?:bonus|soundtracks?)(?: |$)/.test(tag);
  const match=tag.match(/(?:^| )(?:selective|languages?|lang|voice ?packs?|voices?|audio)(?: |$)(.*)/);
  const suffix=match?.[1] ?? (optional ? tag.split("optional ").at(-1) : "");
  const tokens=new Set(suffix.split(" "));
  const codes=packCodes.filter(code=>aliases[code].some(alias=>tokens.has(alias) ||
    (alias.includes(" ") && suffix.includes(alias))));
  const dlc=/^(?:fg )?(?:(?:optional|selective) )?(?:dlcs?|expansions?|add ons?)(?: |$)/.test(tag) ||
    /^(?:fg )?(?:optional|selective) .+ dlcs?(?: |$)/.test(tag);
  const extra=/^(?:fg )?(?:(?:optional|selective) )?(?:multi ?player|bonus|extras?|soundtracks?|ost|artbook|non campaign|hd textures?|4k|videos?|credits)(?: |$)/.test(tag);
  const pack=!dlc && !extra && (codes.length>0 || !!match && !optional);
  return {optional:optional || extra, codes:pack?codes:[], pack,dlc};
}

// Unknown selective packs stay selected. If an expected language is
// unavailable, pause automatic transfer so the selection can be reviewed.
export function applyPreferences(items,profile,overrides={}) {
  const want=profile.packs;
  const offered=new Set();
  for(const item of items) {
    const {optional,pack,codes,dlc}=classify(item.name);
    item.type=dlc ? "DLC" : pack ? "Langue" : optional ? "Option" : "Jeu";
    const languageOK=!want.length || !codes.length || codes.some(code=>want.includes(code));
    if (pack && !optional) for(const code of codes) offered.add(code);
    item.preferred=(!optional || profile.extras || pack && want.length>0) && languageOK;
    item.checked=savedChoice(overrides,item.name) ?? item.preferred;
  }
  return offered.size>0 && want.some(code=>!offered.has(code));
}

// Only a fresh, user-requested article can start a peer transfer. Keep this
// independent of the send setting for archive batches and JDownloader.
export function autoTorrents(settings){
  return settings.manager && (settings.autoTorrents ?? settings.auto);
}

export function automaticReady(job) {
  const selection=chosen(job);
  const torrent=selection.some(i=>i.torrent);
  if(torrent && (selection.length!==1 || job.review || !autoTorrents(job.settings)))return false;
  return (torrent || job.settings.auto) && !job.submitted && !job.restored && !job.problem &&
    job.items.every(item=>item.checked===item.preferred) &&
    completeBatch(selection,job.listFailure && !job.onlyMirrorFailure || job.mirrorProblem ||
      job.warnings?.some(w=>!(job.onlyMirrorFailure && w.key==="sourceListFailure") && w.key!=="gaps") ||
      job.noLanguage || gaps(selection).length>0);
}

// A category may contain more than 250 volumes. For large edits keep
// exact part strings (including zero padding) in one entry per family.
// NUL cannot appear in an accepted filename. No URLs enter this map.
const volumePattern=/^(.*[._ -]part[._ -]?)(\d{1,5})(\.(?:rar|zip|7z))$/i;
function historyChoices(edits){
  const entries=Object.create(null);
  for(const {name,checked} of edits){
    const part=edits.length>250 && name.match(volumePattern);
    if(!part)entries[name]=checked;
    else (entries[part[1]+"\0"+part[3]]??=Object.create(null))[part[2]]=checked;
  }
  return entries;
}
function savedChoice(overrides,name){
  if(Object.hasOwn(overrides,name))return !!overrides[name];
  const part=name.match(volumePattern);
  if(!part)return;
  const group=overrides[part[1]+"\0"+part[3]];
  if(group && Object.hasOwn(group,part[2]))return !!group[part[2]];
}

export const HISTORY_LIMIT=20;

export function record(job) {
  const source=new URL(job.url);
  const selection=chosen(job);
  // Paste fragments are decryption keys. The durable history never includes
  // them, signed host links, pasted mirrors or the response bodies.
  if(source.hostname==="paste.fitgirl-repacks.site") source.hash="";
  if(source.hostname==="fuckingfast.co") source.search="";
  const edits=job.items.filter(i=>i.checked!==i.preferred);
  const choices=job.items.length ? historyChoices(edits) : job.overrides;
  const overrides=Object.fromEntries(Object.entries(choices || {}).slice(0,250));
  return {id:job.id,url:source.href,title:job.title.slice(0,260),time:job.time,
    meta:job.meta,phase:job.phase,submitted:!!job.submitted,native:!!job.nativeBatch,total:job.attachmentName?1:selection.length,
    ready:job.attachmentName?1:selection.filter(directReady).length,
    packs:job.settings.packs,extras:job.settings.extras,
    overrides,review:!!job.review || Object.keys(choices || {}).length>250};
}

export function rememberJob(previous,job) {
  const entry=record(job);
  return [entry,...previous.filter(x=>x.id!==entry.id && x.url!==entry.url)].slice(0,HISTORY_LIMIT);
}

export function interrupt(job) {
  if(!job || !active(job.phase)) return job;
  job.phase=job.phase==="sending" ? "jdUnknown" : "paused";
  job.detail=null;
  for(const item of job.items) {
    if(!item.direct && ["loading","retrying","recovering"].includes(item.state)) item.state="waiting";
  }
  return job;
}
