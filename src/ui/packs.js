import {t} from "../core/i18n.js";
import {classify} from "../core/preferences.js";
import {packGroups,packName} from "../core/fitgirl.js";

const $=id=>document.getElementById(id);
const titles={Jeu:"baseGame",Langue:"languages",DLC:"dlc",Option:"optionPacks"};
let boxes=[];
function caption(name,type,names){
  const plain=packName(name);
  if(type==="Langue"){
    const locale={brazilian:"pt-BR",mexican:"es-MX",latam:"es-419","traditional chinese":"zh-Hant","simplified chinese":"zh-Hans"}[plain.toLowerCase()];
    if(typeof locale==="string")return names.of(locale);
    const {codes}=classify(name);
    if(codes.length && !/brazilian|mexican|latam|simplified|traditional|castilian/i.test(plain)){
      const label=codes.map(code=>names.of(code)).join(" + ");
      return label[0].toLocaleUpperCase()+label.slice(1);
    }
  }
  if(/^multi ?player( files)?$/i.test(plain))return t("packMP");
  if(/^bonus( content)?$/i.test(plain))return t("packBonus");
  if(/^4k textures?$/i.test(plain))return t("pack4k");
  return plain[0].toLocaleUpperCase()+plain.slice(1);
}

function checkbox(holder,title,indices,type,pack){
  const label=document.createElement("label");
  const input=document.createElement("input");
  const name=document.createElement("span");
  const count=document.createElement("span");
  input.type="checkbox";
  if(pack)input.dataset.pack=pack;
  else input.dataset.category=type;
  input.setAttribute("aria-label",title);
  name.textContent=title;
  name.dir="auto";
  if(pack)name.title=pack;
  count.className="packCount";
  count.dir="auto";
  label.append(input,name);
  holder.append(label);
  (holder.tagName==="SUMMARY"?holder:label).append(count);
  input.dataset.box=boxes.length;
  boxes.push({input,count,indices});
}

function build(items,lang){
  const names=new Intl.DisplayNames([lang],{type:"language"});
  const fragment=document.createDocumentFragment();
  boxes=[];
  for(const {type,indices,packs} of packGroups(items)){
    const row=document.createElement(packs.size?"details":"div");
    const heading=packs.size?document.createElement("summary"):row;
    row.className="packRow";
    row.classList.toggle("notOffered",!indices.length);
    if(packs.size)row.append(heading);
    checkbox(heading,t(titles[type]),indices,type);
    if(packs.size){
      const list=document.createElement("div");
      list.className="packItems";
      for(const pack of packs.values()){
        checkbox(list,caption(pack.name,type,names),pack.indices,type,pack.name);
      }
      row.append(list);
    }
    fragment.append(row);
  }
  $("packGroups").replaceChildren(fragment);
}

export function renderPacks(job,lang,busy){
  const panel=$("packChoices"),toggle=$("fileDisclosure");
  const enabled=!!job.packPicker && job.items.length && !job.submitted;
  panel.hidden=!enabled;
  if(!enabled)return !!job.items.length;
  if(panel.dataset.job!==job.id || panel.dataset.lang!==lang || panel.dataset.time!==String(job.time) || panel.dataset.size!==String(job.items.length)){
    panel.dataset.time=job.time;
    if(panel.dataset.job!==job.id)toggle.setAttribute("aria-expanded","false");
    panel.dataset.job=job.id;
    panel.dataset.lang=lang;
    panel.dataset.size=job.items.length;
    build(job.items,lang);
  }
  for(const {input,count,indices} of boxes){
    const n=indices.reduce((sum,index)=>sum+Number(job.items[index].checked),0);
    input.disabled=busy || !indices.length;
    input.indeterminate=n>0 && n<indices.length;
    input.checked=n>0 && n===indices.length;
    count.textContent=indices.length?n+" / "+indices.length:t("noPacks");
  }
  const skipped=job.excluded;
  $("packExcluded").textContent=skipped?.length?t(skipped.length===1?"oneExe":"packExcluded",skipped.length,skipped[0]):"";
  $("packExcluded").title=skipped?.join("\n") || "";
  const open=toggle.getAttribute("aria-expanded")==="true";
  toggle.textContent=open?t("hidePacks"):t("packFiles",job.items.length);
  return open;
}

export function bindPacks(command,render){
  $("packGroups").onchange=event=>{
    const input=event.target;
    const box=boxes[input.dataset.box];
    if(box?.input===input)command("select",{indices:box.indices,value:input.checked});
  };
  $("fileDisclosure").onclick=event=>{
    const button=event.currentTarget;
    button.setAttribute("aria-expanded",String(button.getAttribute("aria-expanded")!=="true"));
    render();
  };
}
