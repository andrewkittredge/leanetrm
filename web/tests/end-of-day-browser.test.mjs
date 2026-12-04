import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync,writeFileSync} from 'node:fs';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';
const report={businessDate:'2026-12-03',observedAt:'2026-12-03T23:00:00Z',scope:'Jobs visible to you',registeredSchedulers:2,page:0,pageSize:50,total:3,
 totals:{sessions:3,recorded:2,missing:1,attention:0,review:1,notEnrolled:1},rows:[
 {session:'london',name:'London close',businessDate:'2026-12-03',dueAt:'2026-12-03T16:30:00Z',closeId:'london-close',closeState:'recorded',processingState:'assessed',issues:0,exceptions:[],enrollments:[{jobId:'london-job',name:'London gas and power',state:'active',actions:['futures.margin','swap.determine'],scanned:true}],tasks:[]},
 {session:'new_york',name:'New York close',businessDate:'2026-12-03',dueAt:'2026-12-03T21:30:00Z',closeId:'ny-close',closeState:'recorded',processingState:'review_required',issues:0,exceptions:[],enrollments:[{jobId:'ny-job',name:'Daily futures margin',state:'active',actions:['futures.margin'],scanned:true}],tasks:[{jobId:'review-job',name:'Review margin',state:'completed',action:'futures.margin',outcome:'review'}]},
 {session:'west',name:'West coast close',businessDate:'2026-12-03',dueAt:'2026-12-03T22:30:00Z',closeId:null,closeState:'missing',processingState:'not_enrolled',issues:0,exceptions:[],enrollments:[],tasks:[]}]};
const html='<meta name="viewport" content="width=device-width, initial-scale=1"><link rel="stylesheet" href="/app.css"><style>body{display:block}#host{padding:24px;max-width:1280px;margin:auto;font-family:system-ui,sans-serif}</style><style>'+readFileSync(new URL('../src/end-of-day.css',import.meta.url),'utf8')+'</style><main id="host"></main>';
test('end of day separates recorded prices, reviews and missing setup, and ignores late replies after identity changes',
 {skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(html,async(evaluate,command)=>{
 await evaluate(`(async()=>{const{setupEndOfDay}=await import('/end-of-day.js');window.sent=[];window.actor='first';window.view=setupEndOfDay(document.getElementById('host'),{
 api:async(path,body)=>{sent.push({path,body});if(window.defer)return new Promise((resolve,reject)=>{window.reply=resolve;window.fail=reject});return ${JSON.stringify({...report,rows:report.rows.map(row=>({...row,configurationState:'scheduled'}))})};},act:work=>window.waiting=work(),busy:()=>false,identity:()=>actor,instant:at=>at,openJobs:()=>{}});})()`);
 assert.equal((await evaluate('sent')).length,0,'No business day is silently selected');
 await evaluate(`document.querySelector('[data-eod=date]').value='2026-12-03';document.querySelector('[data-eod=inspect]').click();waiting`);
 assert.deepEqual(await evaluate('sent[0]'),{path:'jobs/end-of-day',body:{businessDate:'2026-12-03',page:0}});
 assert.match(await evaluate('document.body.textContent'),/Prices recorded/);
 assert.match(await evaluate('document.body.textContent'),/Review required/);
 assert.match(await evaluate('document.body.textContent'),/No sweep enrolled/);
 await evaluate("document.querySelectorAll('.eod-lane')[1].click()");
 assert.match(await evaluate("document.querySelector('.eod-detail').textContent"),/Review proposal/);
 assert.match(await evaluate("document.querySelector('.eod-detail').textContent"),/not payment confirmation or financial sign-off/);
 await command('Emulation.setDeviceMetricsOverride',{width:1280,height:1000,deviceScaleFactor:1,mobile:false});
 await evaluate('new Promise(resolve=>requestAnimationFrame(()=>resolve(true)))');
 if(process.env.OPENETRM_EOD_SCREENSHOT){const capture=await command('Page.captureScreenshot',{format:'png',captureBeyondViewport:true});writeFileSync(process.env.OPENETRM_EOD_SCREENSHOT,Buffer.from(capture.data,'base64'));}
 await command('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 await evaluate('new Promise(resolve=>requestAnimationFrame(()=>resolve(true)))');
 assert.equal(await evaluate('innerWidth'),390);
 assert.equal(await evaluate('document.documentElement.scrollWidth<=innerWidth'),true,'The phone layout must fit the viewport');
 if(process.env.OPENETRM_EOD_MOBILE_SCREENSHOT){const capture=await command('Page.captureScreenshot',{format:'png',captureBeyondViewport:true});writeFileSync(process.env.OPENETRM_EOD_MOBILE_SCREENSHOT,Buffer.from(capture.data,'base64'));}
 await evaluate("window.defer=true;document.querySelector('[data-eod=inspect]').click()");
 await evaluate("actor='second';view.reset()");
 await evaluate(`reply(${JSON.stringify({...report,rows:report.rows.map(row=>({...row,configurationState:'scheduled'}))})});waiting`);
 assert.doesNotMatch(await evaluate('document.body.textContent'),/London close|New York close/);
 await evaluate("document.querySelector('[data-eod=date]').value='2026-12-03';document.querySelector('[data-eod=inspect]').click()");
 const large={...report,rows:report.rows.map((row,index)=>({...row,configurationState:'scheduled',tasks:index===0?Array.from({length:150},(_,i)=>({jobId:'task-'+i,name:'Synthetic task '+i,state:'completed',action:'futures.margin',outcome:'automatic'})):row.tasks}))};
 await evaluate(`reply(${JSON.stringify(large)});waiting`);
 await evaluate("document.querySelector('.eod-lane').click()");
 assert.equal(await evaluate("document.querySelectorAll('.eod-detail tbody tr').length"),100);
 await evaluate("[...document.querySelectorAll('.eod-detail button')].find(b=>b.textContent==='Next details').click()");
 assert.equal(await evaluate("document.querySelectorAll('.eod-detail tbody tr').length"),51);
 assert.match(await evaluate("document.querySelector('.eod-detail').textContent"),/Synthetic task 149/);
 await evaluate("document.querySelector('[data-eod=inspect]').click();actor='third';view.reset();fail(Error('The previous reader lost access'));waiting");
 assert.doesNotMatch(await evaluate('document.body.textContent'),/London close|Synthetic task/);
}));
