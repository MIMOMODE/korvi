import test from "node:test";
import assert from "node:assert/strict";
import {accountPermission} from "../src/core/myjd.js";

test("The optional MyJDownloader account checks Gecko consent including revocation",async()=>{
  const consent=["personallyIdentifyingInfo","authenticationInfo"];
  let calls=0,granted=[];
  const api={
    runtime:{getManifest:()=>({browser_specific_settings:{gecko:{data_collection_permissions:{optional:consent}}}})},
    permissions:{
      getAll:async()=>({data_collection:granted}),
      request:async input=>{
        assert.deepEqual(input,{data_collection:consent});
        calls++;
        return false;
      }
    }
  };
  assert.equal(await accountPermission(false,api),false);
  assert.equal(calls,0);
  assert.equal(await accountPermission(true,api),false);
  assert.equal(calls,1);
  granted=consent;
  assert.equal(await accountPermission(false,api),true);
  granted=consent.slice(1);
  assert.equal(await accountPermission(false,api),false);
  assert.equal(await accountPermission(false,{runtime:{getManifest:()=>({})}}),true);
});
