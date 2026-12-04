import {renderRegularTable} from './regular-table.js';

type Work={jobId:string;name:string;state:string;action?:string;actions?:string[];scanned?:boolean;outcome?:string|null;error?:string|null;dispatch?:{reason:string;worker:string;observedAt:string}|null};
type Session={session:string;name:string;businessDate:string;dueAt:string|null;closeId:string|null;closeState:string;configurationState:string;processingState:string;issues:number;exceptions:{action:string;state:string;reason:string|null}[];enrollments:Work[];tasks:Work[]};
type Report={businessDate:string;observedAt:string;scope:string;registeredSchedulers:number;page:number;pageSize:number;total:number;rows:Session[];
 totals:{sessions:number;recorded:number;missing:number;attention:number;review:number;notEnrolled:number}};
const labels:Record<string,string>={recorded:'Prices recorded',missing:'Close overdue',upcoming:'Before cutoff',calendar_closed:'Calendar closed',configuration_missing:'Session needs setup',clock_unavailable:'Clock needs review',close_unavailable:'Close unavailable',
 not_enrolled:'No sweep enrolled',awaiting_close:'Waiting for close',attention:'Needs attention',review_required:'Review required',pending:'Processing pending',assessed:'Enrolled scope assessed',
 owner_permission_missing:'Owner or delegation needs permission',worker_permission_missing:'Worker needs permission',
 'futures.margin':'Futures margin','option.expiry':'Option expiry','swap.determine':'Swap determination',manual:'Manual action',review:'Review proposal',automatic:'Executed'};
const label=(v:string)=>labels[v]??v.replaceAll('_',' ');
const el=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;return n;};

export function setupEndOfDay(host:HTMLElement,o:{api:<T>(path:string,body?:unknown)=>Promise<T>;act:(w:()=>Promise<void>)=>Promise<void>;busy:()=>boolean;identity:()=>string;instant:(at:string)=>string;openJobs:()=>void}){
 let generation=0,report:Report|undefined,page=0;
 host.classList.add('eod-page');
 const hero=el('div');hero.className='eod-hero';
 const intro=el('div'),kicker=el('p','OPERATIONS / DAILY CLOSE');kicker.className='eod-kicker';
 intro.append(kicker,el('h2','Bring the day into focus.'),el('p','Recorded prices. Enrolled processing. Every exception in sight.'));
 const stamp=el('p','Choose a business day to inspect the close sessions.');stamp.className='eod-stamp';intro.append(stamp);
 const orb=el('div');orb.className='eod-orbit';orb.setAttribute('aria-hidden','true');orb.append(el('span','EOD'));hero.append(intro,orb);
 const form=el('form');form.className='eod-controls card';
 const dateLabel=el('label','Business day'),date=el('input');date.type='date';date.required=true;date.dataset.eod='date';dateLabel.append(date);
 const refresh=el('button','Inspect day');refresh.type='submit';refresh.dataset.eod='inspect';
 const jobs=el('button','Configure jobs ↗');jobs.type='button';jobs.className='secondary';jobs.onclick=()=>o.openJobs();form.append(dateLabel,refresh,jobs);
 const status=el('p');status.setAttribute('role','status');status.className='field-help';
 const metrics=el('div');metrics.className='eod-metrics';const lanes=el('div');lanes.className='eod-lanes';lanes.setAttribute('aria-label','Close session progress');
 const tableCard=el('section');tableCard.className='card';const table=el('div');tableCard.append(el('h3','Session ledger'),el('p','Select a session to inspect its enrolled work and exceptions.'),table);
 const detail=el('section');detail.className='card eod-detail';detail.hidden=true;
 const pager=el('div');pager.className='actions';const previous=el('button','Previous sessions'),next=el('button','Next sessions');previous.type=next.type='button';previous.className=next.className='secondary';pager.append(previous,next);
 host.append(hero,form,status,metrics,lanes,tableCard,pager,detail);
 function detailTable(target:HTMLElement,key:string,scope:string,headers:string[],rows:string[][]){
  let offset=0;const grid=el('div'),controls=el('div');controls.className='actions';target.append(grid,controls);
  const back=el('button','Previous details'),forward=el('button','Next details'),position=el('span');back.type=forward.type='button';back.className=forward.className='secondary';
  function paint(){renderRegularTable(grid,key,scope+':'+offset,headers,rows.slice(offset,offset+100),[],o.busy);
   back.disabled=o.busy()||offset===0;forward.disabled=o.busy()||offset+100>=rows.length;position.textContent=`Rows ${offset+1}–${Math.min(offset+100,rows.length)} of ${rows.length}`;}
  back.onclick=()=>{if(offset>0){offset-=100;paint();}};forward.onclick=()=>{if(offset+100<rows.length){offset+=100;paint();}};
  if(rows.length>100)controls.append(back,position,forward);paint();
 }
 function sync(){refresh.disabled=o.busy();previous.disabled=o.busy()||!report||page===0;next.disabled=o.busy()||!report||(page+1)*report.pageSize>=report.total;}
 function select(row:Session){
  detail.replaceChildren();detail.hidden=false;
  detail.append(el('p','SESSION DETAILS'),el('h3',row.name),el('p',`${label(row.closeState)} · ${label(row.processingState)}`));
  if(row.configurationState!=='scheduled')detail.append(el('p',`Current calendar configuration: ${label(row.configurationState)}. Recorded close evidence remains separate.`));
  if(row.issues)detail.append(el('p',`${row.issues} assessed occurrences need configuration or were excluded from physical delivery.`));
  if(row.exceptions.length){const exceptions=el('div');detail.append(exceptions);
   detailTable(exceptions,'eod-exceptions',o.identity()+':'+row.session,['Action','Assessment','Dispatch reason'],row.exceptions.map(e=>[label(e.action),label(e.state),e.reason?label(e.reason):'']));}
  const work=el('div');detail.append(work);
  detailTable(work,'eod-work',o.identity()+':'+row.session,['Work','Action','State','Outcome','Waiting reason / failure'],
   [...row.enrollments,...row.tasks].map(w=>[w.name,w.action?label(w.action):(w.actions??[]).map(label).join(', '),label(w.state),w.outcome?label(w.outcome):w.scanned===true?'Scope assessed':'',
    w.dispatch?`${label(w.dispatch.reason)} · ${w.dispatch.worker} · observed ${o.instant(w.dispatch.observedAt)}`:w.error?label(w.error):'']));
  if(!row.enrollments.length)detail.append(el('p','This view has no sweep enrollment for this session and day. Configure books, actions and saved policies in Jobs.'));
  detail.append(el('p','Scope assessed means the enrolled books were inspected. It is not payment confirmation or financial sign-off.'));
 }
 function draw(){
  metrics.replaceChildren();lanes.replaceChildren();table.replaceChildren();detail.replaceChildren();detail.hidden=true;
  if(!report){stamp.textContent='Choose a business day to inspect the close sessions.';status.textContent=date.value?'Inspect the selected day to load its status.':'';sync();return;}
  stamp.textContent=`${report.businessDate} · observed ${o.instant(report.observedAt)}`;
  status.textContent=`${report.scope}. ${report.registeredSchedulers} scheduler registrations (not a live heartbeat). Counts cover this page's ${report.rows.length} sessions.`;
  for(const [name,value,tone] of [['Prices recorded',report.totals.recorded,'good'],['Closes overdue',report.totals.missing,'bad'],['Need attention',report.totals.attention,'bad'],['Awaiting review',report.totals.review,'warn'],['No enrollment',report.totals.notEnrolled,'muted']] as const){
   const card=el('div');card.className='eod-metric '+tone;card.append(el('span',name),el('strong',String(value)));metrics.append(card);
  }
  // Every lane is a visualization of a returned session, not a second calculation of readiness.
  for(const row of report.rows){
   const lane=el('button');lane.type='button';lane.className='eod-lane';lane.dataset.state=row.processingState;lane.onclick=()=>select(row);
   const name=el('div');name.append(el('strong',row.name),el('small',row.dueAt?`Cutoff ${o.instant(row.dueAt)}`:label(row.closeState)));
   const track=el('div');track.className='eod-track';
   for(const [title,state] of [['Prices',row.closeState],['Processing',row.processingState],['Outcome',row.processingState==='assessed'?'assessed':row.processingState]] as const){
    const stage=el('div');stage.className='eod-stage';stage.dataset.state=state;const dot=el('i');stage.append(dot,el('span',title));track.append(stage);
   }
   const badge=el('span',label(row.processingState));badge.className='eod-badge';lane.append(name,track,badge);lanes.append(lane);
  }
  renderRegularTable(table,'eod-sessions',o.identity(),['Session','Cutoff','Close','Processing','Exceptions'],report.rows.map(r=>[r.name,r.dueAt?o.instant(r.dueAt):'—',label(r.closeState),label(r.processingState),String(r.issues)]),[4],o.busy,{onRowActivate:index=>select(report!.rows[index])});
  sync();
 }
 async function load(){
  if(!date.value){sync();return;}
  const version=++generation,identity=o.identity(),selectedDay=date.value,requestedPage=page;
  try{
   const value=await o.api<Report>('jobs/end-of-day',{businessDate:selectedDay,page:requestedPage});
   if(version!==generation||identity!==o.identity()||date.value!==selectedDay)return;
   if(value.businessDate!==selectedDay||value.page!==requestedPage||!Array.isArray(value.rows)||!value.totals||!value.rows.every(r=>Array.isArray(r.enrollments)&&Array.isArray(r.tasks)&&Array.isArray(r.exceptions)))throw Error('The end-of-day report is incomplete. Refresh the day.');
   report=value;draw();
  }catch(error){if(version!==generation||identity!==o.identity()||date.value!==selectedDay)return;report=undefined;draw();status.textContent='The day could not be loaded. Refresh to try again.';throw error;}
 }
 form.onsubmit=event=>{event.preventDefault();page=0;void o.act(load);};
 date.oninput=()=>{generation++;page=0;report=undefined;draw();};
 previous.onclick=()=>{if(page>0){page--;void o.act(load);}};next.onclick=()=>{page++;void o.act(load);};
 sync();return {load,sync,refresh:draw,reset(){generation++;report=undefined;page=0;date.value='';stamp.textContent='Choose a business day to inspect the close sessions.';status.textContent='';draw();}};
}
