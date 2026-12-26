// Run with Node 22.15+ from any directory. No package downloads are needed.
import {readFile,writeFile,readdir,mkdir} from "node:fs/promises";
import {fileURLToPath,pathToFileURL} from "node:url";
import {resolve,join} from "node:path";
import {crc32} from "node:zlib";
import {PRODUCT,CATALOG,validateCatalog,sha256,MAX_BYTES,readZip} from "../src/update/archive.js";
import assert from "node:assert/strict";

const root=fileURLToPath(new URL("../",import.meta.url));

// Store instead of compressing. These small archives can be verified and
// unpacked with the browser alone, without shipping a compression library.
export function zip(entries) {
  const records=[],directory=[];
  let offset=0;
  for (const [path,bytes] of entries) {
    const name=Buffer.from(path);
    const h=Buffer.alloc(30);
    h.writeUInt32LE(0x04034b50);
    h.writeUInt16LE(20,4);
    h.writeUInt16LE(33,12); // 1980-01-01, fixed for reproducible releases
    h.writeUInt32LE(crc32(bytes),14);
    h.writeUInt32LE(bytes.length,18);
    h.writeUInt32LE(bytes.length,22);
    h.writeUInt16LE(name.length,26);
    records.push(h,name,bytes);
    const central=Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50);
    central.writeUInt16LE(20,4);
    h.copy(central,6,4,30);
    central.writeUInt32LE(offset,42);
    directory.push(central,name);
    offset+=h.length+name.length+bytes.length;
  }
  const table=Buffer.concat(directory), end=Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50);
  end.writeUInt16LE(entries.size,8);
  end.writeUInt16LE(entries.size,10);
  end.writeUInt32LE(table.length,12);
  end.writeUInt32LE(offset,16);
  return Buffer.concat([...records,table,end]);
}

async function collect(folder,list) {
  for (const entry of await readdir(join(root,folder),{withFileTypes:true})) {
    const path=folder+"/"+entry.name;
    if(entry.isDirectory()) await collect(path,list);
    else if(entry.isFile()) list.push(path);
    else throw new Error("Unexpected non-file: "+path);
  }
}

// Chrome compares numeric versions. Only prerelease downloads use the display label.
export async function bundle({firefox=false}={}) {
  const paths=["manifest.json","index.html"];
  for (const folder of ["_locales","assets","src"]) await collect(folder,paths);
  const entries=new Map();
  for(const path of paths.sort()) entries.set(path,await readFile(join(root,path)));
  const manifest=JSON.parse(entries.get("manifest.json"));
  if(firefox){
    delete manifest.key;
    delete manifest.minimum_chrome_version;
    delete manifest.version_name;
    manifest.background={scripts:[manifest.background.service_worker],type:"module"};
    manifest.browser_specific_settings={gecko:{
      id:"korvi@mimomode.github.io",strict_min_version:"140.0",
      data_collection_permissions:{
        required:["browsingActivity","websiteContent","websiteActivity"],
        optional:["personallyIdentifyingInfo","authenticationInfo"]
      }
    }};
    entries.set("manifest.json",Buffer.from(JSON.stringify(manifest,null,2)+"\n"));
  }
  const catalog={name:manifest.name,version:manifest.version,files:{}};
  for(const [path,bytes] of entries) catalog.files[path]=await sha256(bytes);
  validateCatalog(catalog,manifest.version);
  const index=Buffer.from(JSON.stringify(catalog,null,2)+"\n");
  entries.set(CATALOG,index);
  const data=zip(entries);
  assert.ok(data.length<=MAX_BYTES);
  assert.equal(readZip(data).size,entries.size);
  const file=PRODUCT+"-v"+manifest.version+".zip";
  return {data,index,file,manifest,entries};
}

if(process.argv[1] && pathToFileURL(resolve(process.argv[1])).href===import.meta.url) {
  const gecko=process.argv.includes("--gecko");
  const {data,index,file:archive}=await bundle({firefox:gecko});
  const file=gecko?archive.replace(".zip","-gecko-unsigned.zip"):archive;
  if (process.argv.includes("--check")) {
    assert.deepEqual(await readFile(join(root,CATALOG)),index,"Rebuild release-files.json with npm run build");
  } else {
    await mkdir(join(root,"dist"),{recursive:true});
    if(!gecko)await writeFile(join(root,CATALOG),index);
    await writeFile(join(root,"dist",file),data);
    await writeFile(join(root,"dist",file+".sha256"),await sha256(data)+"  "+file+"\n");
  }
  console.log(file, data.length, "bytes",await sha256(data));
}
