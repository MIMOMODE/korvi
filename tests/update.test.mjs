import test from "node:test";
import assert from "node:assert/strict";
import {bundle,zip} from "../scripts/build.mjs";
import {CATALOG,PRODUCT,allowed,readZip,sha256,newer,unpack} from "../src/update/archive.js";
import {selectRelease,latest,download} from "../src/update/github.js";
import {install} from "../src/update/install.js";

const {manifest,entries,index,data,file}=await bundle();
const version=manifest.version, digest="sha256:"+await sha256(data);
const previous={...manifest,version:"0.9"};
const asset={id:1234,name:file,state:"uploaded",size:data.length,digest};
const signature={id:2345,name:file+".sig",state:"uploaded",size:64};
const metadata={tag_name:"v"+version,prerelease:false,draft:false,assets:[asset,signature]};
const release=selectRelease(metadata,previous.version);
const next=await unpack(data,release,previous);
const previousFiles=new Map(entries);
previousFiles.set("manifest.json",Buffer.from(JSON.stringify(previous)));
previousFiles.set("src/ui/app.js",Buffer.from("// earlier version"));
const previousIndex=JSON.parse(index);
previousIndex.version=previous.version;
for (const [path,bytes] of previousFiles) {
  if (path!==CATALOG) previousIndex.files[path]=await sha256(bytes);
}
const catalog=Buffer.from(JSON.stringify(previousIndex));
previousFiles.set(CATALOG,catalog);

test("release policy compares numeric stable versions and only uses the exact asset",()=>{
  assert.ok(newer("1.10","1.9.9"));
  assert.ok(!newer("1.0","1.0.0"));
  assert.ok(!newer("1.0","2.0"));
  assert.equal(selectRelease(metadata,version),null);
  assert.equal(file,PRODUCT+"-v"+version+".zip");
  for(const override of [{assets:[asset]},{assets:[asset,signature,signature]},{prerelease:true},{draft:true},{tag_name:"v2.0-rc1"},{tag_name:"v1.000"},
    {assets:[{...asset,digest:null}]},{assets:[{...asset,name:"source.zip"}]},{assets:[asset,asset]}]){
    assert.throws(()=>selectRelease({...metadata,...override},"0.9"));
  }
});

test("an installer-only release is current or requires a manual update",()=>{
  const release={...metadata,assets:[{name:PRODUCT+"-Manager-v"+version+"-setup.exe",state:"uploaded"}]};
  assert.equal(selectRelease(release,version),null);
  assert.throws(()=>selectRelease(release,previous.version),{code:"manualUpdate"});
});

test("an installer-only patch release upgrades 1.3 and 1.3.0 exactly once",()=>{
  const patch={...metadata,tag_name:"v1.3.1",assets:[{name:"Korvi-Manager-v1.3.1-setup.exe",state:"uploaded"}]};
  for(const current of ["1.3","1.3.0"])assert.throws(()=>selectRelease(patch,current),{code:"manualUpdate"});
  for(const current of ["1.3.1","1.3.2"])assert.equal(selectRelease(patch,current),null);
});

test("the Firefox event page uses the same reviewed scripts, version and permissions",async()=>{
  const firefox=await bundle({firefox:true});
  const gecko=firefox.manifest.browser_specific_settings.gecko;
  assert.equal(gecko.id,"korvi@mimomode.github.io");
  assert.deepEqual(gecko.data_collection_permissions,{
    required:["browsingActivity","websiteContent","websiteActivity"],
    optional:["personallyIdentifyingInfo","authenticationInfo"]
  });
  assert.equal(firefox.manifest.version,version);
  assert.deepEqual(firefox.manifest.background,{scripts:["src/launch.js"],type:"module"});
  assert.equal(firefox.manifest.key,undefined);
  assert.equal(firefox.manifest.minimum_chrome_version,undefined);
  for(const key of ["permissions","optional_permissions","host_permissions","content_security_policy"])
    assert.deepEqual(firefox.manifest[key],manifest[key]);
  const hashes=JSON.parse(firefox.index).files;
  for(const [path,bytes] of firefox.entries){
    if(path===CATALOG) continue;
    if(path!=="manifest.json")assert.deepEqual(bytes,entries.get(path));
    assert.equal(hashes[path],await sha256(bytes));
  }
  assert.equal(firefox.entries.size,entries.size);
  assert.deepEqual((await bundle()).manifest,manifest);
});

test("only the release API supplies metadata and bytes, without credentials",async t=>{
  const api="https://api.github.com/repos/MIMOMODE/korvi/releases/";
  const requests=[];
  t.mock.method(globalThis,"fetch",async (url,options)=>{
    requests.push([url,options.credentials,options.headers.Accept]);
    const res=new Response(url.endsWith("latest") ? JSON.stringify(metadata) : url.endsWith("2345") ? new Uint8Array(64) : data);
    Object.defineProperty(res,"url",{value:url});
    return res;
  });
  const info=await latest(previous.version);
  await assert.rejects(download(info,previous),{code:"invalidSignature"});
  assert.deepEqual(requests,[
    [api+"latest","omit","application/vnd.github+json"],
    [api+"assets/2345","omit","application/octet-stream"],
    [api+"assets/1234","omit","application/octet-stream"]
  ]);
});

test("release archive is reproducible and includes only the extension",async()=>{
  assert.equal((await bundle()).data.compare(data),0);
  assert.equal(manifest.name,PRODUCT);
  assert.ok(entries.has(CATALOG));
  assert.ok(entries.has("manifest.json"));
  assert.ok(![...entries.keys()].some(path=>/^(scripts|docs|tests|\.git|dist)\//.test(path)));
});

test("untrusted ZIP names, duplicate entries, invalid hashes and extra permissions are refused",async()=>{
  for(const path of ["../file","src/../app.js","src/a\\b.js","src/nul.js","C:/evil","/x",".git/config","src/foo.js:more","src/update/Foo.js"]){
    assert.equal(allowed(path),false);
    assert.throws(()=>readZip(zip(new Map([[path,Buffer.from("x")]]))));
  }
  const bad=Buffer.from(data); bad[40]^=1;
  await assert.rejects(unpack(bad,release,previous),{code:"invalidRelease"});
  await assert.rejects(unpack(data,release,{...previous,permissions:[]}),{code:"manualUpdate"});
  const changed=new Map(entries);
  changed.set("src/ui/app.js",Buffer.from("changed"));
  const forged=zip(changed);
  await assert.rejects(unpack(forged,{...release,size:forged.length,digest:"sha256:"+await sha256(forged)},previous),{code:"invalidRelease"});
  const names=zip(new Map([["src/aa.js",Buffer.from("a")],["src/bb.js",Buffer.from("b")]]));
  assert.throws(()=>readZip(Buffer.from(names.toString("latin1").replaceAll("src/bb.js","src/aa.js"),"latin1")));
});

// In-memory File System Access API with a configurable one-shot write error.
function folder(failPath) {
  const files=new Map(previousFiles), writes=[];
  const directory=(prefix="")=>({
    getDirectoryHandle:async name=>directory(prefix+name+"/"),
    removeEntry:async name=>files.delete(prefix+name),
    async getFileHandle(name,{create=false}={}) {
      const path=prefix+name;
      if (!files.has(path) && !create) throw new DOMException("absent","NotFoundError");
      return {
        getFile:async()=>new Blob([files.get(path)]),
        createWritable:async()=>{
          let bytes;
          return {write:async b=>{bytes=Buffer.from(b);},abort:async()=>{},close:async()=>{
            writes.push(path);
            if(failPath===path){failPath=null;throw new Error("simulated disk error");}
            files.set(path,bytes);
          }};
        }
      };
    }
  });
  return {files,writes,handle:directory()};
}

test("valid update changes only managed files and commits the manifest last",async()=>{
  const {files,writes,handle}=folder();
  files.set("notes.txt","keep me");
  await install(handle,catalog,previous.version,next);
  assert.deepEqual(writes,["src/ui/app.js",CATALOG,"manifest.json"]);
  assert.equal(files.get("notes.txt"),"keep me");
  for(const [path,bytes] of entries) assert.deepEqual(files.get(path),bytes);
});

test("wrong folder and edited files do not get overwritten",async()=>{
  for(const [path,code] of [[CATALOG,"wrongFolder"],["index.html","folderChanged"]]){
    const {files,writes,handle}=folder();
    files.set(path,Buffer.from("different"));
    await assert.rejects(install(handle,catalog,previous.version,next),{code});
    assert.deepEqual(writes,[]);
  }
});

test("disk failure restores the previous files",async()=>{
  const {files,handle}=folder("manifest.json");
  await assert.rejects(install(handle,catalog,previous.version,next),{code:"writeFailed"});
  assert.deepEqual(files,previousFiles);
});
