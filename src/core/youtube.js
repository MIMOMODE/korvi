import {publicSource,outputName} from "./capture.js";
import {problem} from "./i18n.js";

// Only the video identity is portable. Never forward a playlist, a playback
// token, a cookie, an ad URL or an MSE blob to Manager.
export function youtubeId(raw){
  const url=publicSource(raw);
  if(!url || !["www.youtube.com","youtube.com","m.youtube.com"].includes(url.hostname))return;
  const ids=url.searchParams.getAll("v");
  if(url.pathname==="/watch"){
    if(ids.length===1 && /^[\w-]{11}$/.test(ids[0]))return ids[0];
  }else if(!ids.length)return /^\/shorts\/([\w-]{11})\/?$/.exec(url.pathname)?.[1];
}

// Executed in the isolated world of the active top frame only. The watch
// container and player can still refer to the previous video after pushState.
export function inspectYouTube(expected,id){
  if(location.href!==expected)return;
  const shorts=location.pathname.startsWith("/shorts/");
  const root=shorts?document.querySelector("ytd-reel-video-renderer[is-active], ytm-reel-video-renderer[is-active]"):
    document.querySelector("ytd-watch-flexy:not([hidden]), ytm-watch");
  const current=root?.getAttribute("video-id");
  if(current && current!==id)return;
  const player=(root || document).querySelector(shorts?"#shorts-player, .html5-video-player":"#movie_player, .html5-video-player");
  if(!player || player.closest("[hidden]") || player.matches(".ad-showing, .ad-interrupting"))return;
  if(player.matches(".ytp-error, .ytp-unavailable, .ytp-offline"))return {issue:"youtubeUnavailable"};
  const video=player.querySelector("video.html5-main-video") || player.querySelector("video");
  if(!video || video.error || video.closest("[hidden]") || video.checkVisibility?.()===false)return;
  if(video.mediaKeys)return {issue:"captureProtected"};
  if(player.matches(".ytp-live") || video.duration===Infinity)return {issue:"youtubeLive"};
  if(!Number.isFinite(video.duration) || video.duration<=0)return;
  const link=player.querySelector("a.ytp-title-link[href]");
  if(link){
    const linked=new URL(link.href).searchParams.get("v");
    if(linked && linked!==id)return;
  }
  const heading=root?.querySelector(shorts?"h2, .ytShortsVideoTitleViewModelShortsVideoTitle":"#title h1, h1");
  const title=heading?.textContent?.trim() || document.title.replace(/^\(\d+\)\s*|\s*[-–]\s*YouTube\s*$/gi,"");
  return {title:title.slice(0,400),duration:Math.max(1,Math.round(video.duration))};
}

export async function watchingYouTube(api){
  const [tab]=await api.tabs.query({active:true,lastFocusedWindow:true});
  if(!tab || tab.incognito!==false || tab.pendingUrl || !Number.isInteger(tab.id))return;
  const id=youtubeId(tab.url);
  if(!id)return;
  const ref={id,tabId:tab.id};
  try{
    const [frame]=await api.scripting.executeScript({target:{tabId:tab.id},func:inspectYouTube,args:[tab.url,id]});
    const data=frame?.result;
    if(!data?.duration)return {...ref,issue:data?.issue || "youtubeWaiting"};
    const title=data.title.replace(/[\u0000-\u001f\u007f-\u009f\u202a-\u202e\u2066-\u2069]/g," ").replace(/\s+/g," ").trim();
    return {...ref,title:title || "YouTube "+id,duration:data.duration};
  }catch{return {...ref,issue:"youtubeAccess"};}
}

export function youtubeFile(video,format){
  if(format!=="mp4" && format!=="mp3")throw problem("badUrl");
  const name=outputName(video.title,format,"YouTube "+video.id);
  return {source:"https://www.youtube.com/watch?v="+video.id,name,media:"youtube-"+format};
}
