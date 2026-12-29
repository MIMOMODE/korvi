// Present files found on the article only. Packs embedded in an archive
// cannot be split. Keep each distinct set of multipart volumes together.
const executable=/\.(?:exe|scr|cmd|lnk|url|bat|ps1|js|vbs|msi|hta|com|pif|dll|cpl|reg)(?:\.|$)/i;
export const categories=["Jeu","Langue","DLC","Option"];

export function prepareFitGirl(job){
  const host=new URL(job.url).hostname;
  if(!["fitgirl-repacks.site","paste.fitgirl-repacks.site"].includes(host) ||
     !job.items.length || job.items.some(i=>i.external || i.torrent))return;
  // A standalone executable would cause the Manager to reject the entire
  // transaction. List it separately, without ever resolving or sending it.
  const skipped=job.items.filter(i=>executable.test(i.name));
  if(skipped.length){
    job.excluded=skipped.map(i=>i.name);
    job.items=job.items.filter(i=>!executable.test(i.name));
  }
  job.packPicker=job.items.some(i=>i.type!=="Jeu") || !!skipped.length;
}

export function packGroups(items){
  const groups=new Map(categories.map(type=>[type,{type,indices:[],packs:new Map()}]));
  for(const [index,item] of items.entries()){
    const group=groups.get(item.type) || groups.get("Jeu");
    group.indices.push(index);
    if(group.type==="Jeu")continue;
    const key=item.name.normalize("NFC").replace(/([._ -]part[._ -]?)\d+(?=\.(?:7z|zip|rar)$)/i,"$1#")
      .replace(/\.\d{3,5}$/,".#").toLowerCase();
    if(!group.packs.has(key))group.packs.set(key,{name:item.name,indices:[]});
    group.packs.get(key).indices.push(index);
  }
  return [...groups.values()];
}

export function packName(name){
  return name.replace(/(?:[._ -]part[._ -]?\d+)?\.(?:rar|zip|7z|bin|iso|dat|\d{3,5})$/i,"")
    .replace(/[-_. ]+fitgirl-repacks\.site[-_. ]*$/i,"")
    .replace(/^fg[-_. ]+/i,"").replace(/^(?:optional|selective)[-_. ]+/i,"")
    .replace(/[-_. ]+/g," ").trim() || name;
}
