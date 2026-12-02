import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "Chrome reconstructs a large report and discards an interrupted read",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<p id="status">Loading report</p>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
   const {hydrateRiskReport}=await import('/risk-report-artifact.js');
   const hash=async bytes=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),b=>b.toString(16).padStart(2,'0')).join('');
   const report={value:'9007199254740993.125',evidence:'δ💡'.repeat(5500000)},bytes=new TextEncoder().encode(JSON.stringify(report));
   const chunks=[],pages=[];
   for(let offset=0;offset<bytes.length;offset+=1048576){
    const data=bytes.slice(offset,offset+1048576),index=chunks.length;
    chunks.push({index,bytes:data.length,sha256:await hash(data)});
    let binary='';for(let i=0;i<data.length;i+=8192)binary+=String.fromCharCode(...data.subarray(i,i+8192));pages.push(btoa(binary));
   }
   const protocol='risk_report_utf8_chunks_v1',digest=await hash(new TextEncoder().encode(protocol+'\\n'+chunks.map(p=>p.index+':'+p.bytes+':'+p.sha256+'\\n').join('')));
   const receipt=()=>({id:'11111111-1111-1111-1111-111111111111',attempt:1,state:'completed',result:null,resultArtifact:{protocol,digest,bytes:bytes.length,chunks}});
   const page=path=>{const index=Number(path.split('/').at(-1));return {id:receipt().id,attempt:1,digest,...chunks[index],data:pages[index]};};
   const complete=await hydrateRiskReport(receipt(),async path=>page(path),()=>{});
   document.querySelector('#status').textContent=complete.result.value;
   const interrupted=receipt();let changed=false,refused=false;
   try{await hydrateRiskReport(interrupted,async path=>{changed=true;return page(path);},()=>{if(changed)throw Error('Changed account');});}catch{refused=true;}
   return {bytes:bytes.length,exact:complete.result.evidence===report.evidence,refused,partial:interrupted.result};
  })()`);
      assert.ok(result.bytes > 30_000_000);
      assert.equal(result.exact, true);
      assert.equal(result.refused, true);
      assert.equal(result.partial, null);
      assert.equal(
        await evaluate("document.querySelector('#status').textContent"),
        "9007199254740993.125",
      );
    }),
);
