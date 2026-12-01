import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
export async function run({command,evaluate,wait,click,persona,check,idle,url,riskReport}){
 const chartTitles=['Simulated loss distribution','Simulated losses · VaR and ES','Convergence by simulation count','Book VaR / ES allocations','Factor correlation'];
 const expectedHash=createHash('sha256').update(JSON.stringify(riskReport.study)).digest('hex');
 await command('Runtime.enable');
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1150,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url});await wait(idle,60000);await persona('risk');
 await evaluate(`location.hash='#risk/job/'+${JSON.stringify(riskReport.jobId)};true`);
 await wait("document.querySelector('#risk-workspace-results .parametric-stat')&&"+idle,60000);
 const charts=await evaluate("Array.from(document.querySelectorAll('#risk-workspace-results .chart[aria-label]'),plot=>({title:plot.getAttribute('aria-label'),rendered:!!plot.querySelector('canvas')}))");
 assert.deepEqual(charts.map(chart=>chart.title).sort(),[...chartTitles].sort());
 assert.ok(charts.every(chart=>chart.rendered),'Every expected chart must render');
 await check('large retained report renders all five Monte Carlo and calibration charts',"document.querySelector('#error').hidden");
 await evaluate("(()=>{const create=URL.createObjectURL;URL.createObjectURL=blob=>{window.__largeReportExport=blob;return create(blob);};})()");
 await click('#risk-workspace-export',60000);await wait(idle,60000);
 const result=await evaluate(`(async()=>{const value=JSON.parse(await window.__largeReportExport.text()),study=value.parts[0].monteCarlo;const hash=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(JSON.stringify(study)))),x=>x.toString(16).padStart(2,'0')).join('');return {hash,paths:study.result.samples,rows:study.matrix.rows.length,draws:study.generation.samples.length,bytes:window.__largeReportExport.size,charts:document.querySelectorAll('#risk-workspace-results .chart[aria-label]').length};})()`);
 assert.equal(result.hash,expectedHash);assert.equal(result.paths,1024);assert.equal(result.rows,1024);assert.equal(result.draws,1024);assert.ok(result.bytes>30_000_000);
 console.log('PASS complete large-report graphics and exact export '+JSON.stringify(result));
}
