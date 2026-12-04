import {displayName,distinctChoices,friendly,referenceName} from './market-view.js';
import {zonedInput} from './user-time.js';

type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type DefinitionChoice={id:string;version:number;code:string;name:string;product:{code:string;name:string;exerciseStyle:string};model:string;solverPolicy:string};
type Choices={
 sessions:{code:string;name:string}[];
 definitions:DefinitionChoice[];
 canEnroll:boolean;
 operation:string;
 discoveryPolicy:string;
 knowledgePolicy:string;
 sensitivityPolicy:string;
 offeredBump:{ticks:number;priceSteps:number|null;absoluteTolerance:string;deltaRelativeTolerance:string;gammaRelativeTolerance:string};
 ticks:{min:number;max:number};
 priceSteps:number[];
 maximumTargets:number;
 maximumPage:number;
 maximumTimeoutSeconds:number;
 maximumAttempts:number;
 minimumIntervalSeconds:number;
 maximumIntervalSeconds:number;
};

const element=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string)=>{
 const n=document.createElement(tag);
 if(text!==undefined)n.textContent=text;
 return n;
};

/** Selections only. The backend matches each close in force for the chosen session,
 * verifies published definitions and active dated shock defaults, and queues vol_surface_fit_v1 jobs. */
export function setupVolSurfaceSweep(host:HTMLElement,o:{
 api:Api;act:(work:()=>Promise<void>)=>Promise<void>;busy:()=>boolean;identity:()=>string;
 zone:()=>string;pending:()=>boolean;mutate:(path:string,body:Record<string,unknown>)=>Promise<void>;
}){
 const root=element('details');root.className='card';
 root.append(element('summary','Volatility surface close sweep'));
 root.append(element('p','Each close in force for the chosen session queues standard volatility surface fits for the selected published surface definitions. Unconfigured sessions fit nothing; replacement closes trigger a fresh refit.'));
 const form=element('form');form.className='lifecycle-form';root.append(form);host.append(root);
 const fields=element('div');fields.className='schedule-fields';form.append(fields);

 function field(key:string,label:string,type='text'){
  const wrap=element('label',label),input=element('input');
  input.type=type;input.dataset.volSurfaceSweep=key;input.required=true;
  wrap.append(input);fields.append(wrap);return input;
 }
 function choice(key:string,label:string,multiple=false){
  const wrap=element('label',label),select=element('select');
  select.dataset.volSurfaceSweep=key;select.required=true;select.multiple=multiple;
  wrap.append(select);fields.append(wrap);return select;
 }
 function options(select:HTMLSelectElement,values:[string,string,boolean?][]){
  const captions=distinctChoices(values.map(([value,label,disabled])=>({value,label,disabled})));
  select.replaceChildren(...select.multiple?[]:[new Option('Choose…','')],...captions.map(({value,label,disabled})=>{
   const option=new Option(label,value);option.disabled=!!disabled;return option;
  }));
 }

 const load=element('button','Load sessions and published surfaces');load.type='button';load.dataset.volSurfaceSweep='choices';form.append(load);
 const name=field('name','Job name');name.maxLength=80;
 const session=choice('session','Close session');
 const from=field('from','First business day','date'),to=field('to','Window end (not included)','date');
 const definitions=choice('definitions','Published surface definitions',true);
 const sensitivityPolicy=choice('sensitivity-policy','Sensitivity policy');
 const ticks=field('ticks','Price bump (trading ticks)','number');ticks.step='1';ticks.min='1';
 const priceSteps=choice('price-steps','Price steps where declared');
 const absTol=field('abs-tolerance','Absolute agreement tolerance');
 const deltaTol=field('delta-tolerance','Delta relative tolerance (0 to 1)');
 const gammaTol=field('gamma-tolerance','Gamma relative tolerance (0 to 1)');
 const discovery=choice('discovery','Discovery'),knowledge=choice('knowledge','Knowledge');
 const due=field('due','First poll','datetime-local'),expires=field('expires','Stop polling at','datetime-local');
 due.step=expires.step='1';
 const dueTime=zonedInput(due,o.zone,o.api),expiryTime=zonedInput(expires,o.zone,o.api);
 const interval=field('interval','Poll every (seconds)','number');
 const pageSize=field('page-size','Definitions per page','number');
 const dispatch=field('dispatch','New fit jobs per page','number');
 const timeout=field('timeout','Page timeout (seconds)','number');
 const attempts=field('attempts','Maximum attempts','number');
 for(const input of [interval,pageSize,dispatch,timeout,attempts]){input.step='1';input.min='1';}

 const note=element('p');form.append(note);
 const enroll=element('button','Enroll surface sweep');enroll.type='button';enroll.dataset.volSurfaceSweep='enroll';form.append(enroll);
 const status=element('p');status.setAttribute('role','status');root.append(status);

 let choices:Choices|undefined,generation=0;
 form.onsubmit=e=>e.preventDefault();
 form.addEventListener('change',()=>sync());

 function sync(){
  const blocked=o.busy()||o.pending();
  for(const input of form.querySelectorAll<HTMLInputElement|HTMLSelectElement|HTMLButtonElement>('input,select,button'))input.disabled=blocked;
  enroll.disabled=blocked||!choices?.canEnroll||!definitions.selectedOptions.length;
  const bumpHint=choices?` Offered baseline bump: ${choices.offeredBump.ticks} tick, ${choices.offeredBump.priceSteps??'no'} price steps, tolerances ${choices.offeredBump.absoluteTolerance} / ${choices.offeredBump.deltaRelativeTolerance} / ${choices.offeredBump.gammaRelativeTolerance}.`:'';
  note.textContent=`Times display in ${o.zone()}. Volatility bump basis and size come from each surface definition’s active dated shock default at the swept close; definitions without a shock default are reported refused.${bumpHint}`;
 }

 load.onclick=()=>void o.act(async()=>{
  const version=++generation,actor=o.identity(),value=await o.api<Choices>('vol-surfaces/sweeps/choices');
  if(version!==generation||actor!==o.identity())return;
  choices=value;
  options(session,value.sessions.map(s=>[s.code,referenceName(s.name,s.code)]));
  options(definitions,value.definitions.map(d=>[
   JSON.stringify([d.id,d.version]),
   `${displayName(d.name)} · Version ${d.version} · ${referenceName(d.product.name,d.product.code)} (${friendly(d.product.exerciseStyle)})`,
  ]));
  options(sensitivityPolicy,[[value.sensitivityPolicy,'Option surface sensitivities (central finite difference)']]);
  options(priceSteps,[['none','Use trading ticks only'],...value.priceSteps.map((s):[string,string]=>[String(s),`${s} price steps where declared`])]);
  options(discovery,[[value.discoveryPolicy,'Every close in force for the session, oldest first']]);
  options(knowledge,[[value.knowledgePolicy,'Fresh certified cut when each fit is queued']]);
  ticks.min=String(value.ticks.min);ticks.max=String(value.ticks.max);
  interval.min=String(value.minimumIntervalSeconds);interval.max=String(value.maximumIntervalSeconds);
  pageSize.max=dispatch.max=String(value.maximumPage);
  timeout.max=String(value.maximumTimeoutSeconds);attempts.max=String(value.maximumAttempts);
  status.textContent=value.canEnroll
   ?'Choose every selection, surface definition and sensitivity setting explicitly before enrolling.'
   :'Enrolling a volatility surface close sweep requires a non-agent account with RunJobs, ReadMarketData, ReadTrades and PublishMarketData permissions.';
  sync();
 });

 enroll.onclick=()=>void o.act(async()=>{
  if(!choices?.canEnroll||!definitions.selectedOptions.length||!form.reportValidity())
   throw Error('Choose one close session, published surface definitions, sensitivity bump settings and execution limits explicitly.');
  const version=generation,actor=o.identity(),dueAt=await dueTime.instant(),expiresAt=await expiryTime.instant();
  if(version!==generation||actor!==o.identity())return;
  const targets=[...definitions.selectedOptions].map(opt=>{
   const [id,ver]=JSON.parse(opt.value) as [string,number];
   return{id,version:ver};
  });
  await o.mutate('vol-surfaces/sweeps/enroll',{
   enrollmentId:crypto.randomUUID(),expectedRevision:0,jobId:null,expectedJobVersion:null,
   source:{
    session:session.value,from:from.value,to:to.value,targets,
    sensitivities:{
     policy:sensitivityPolicy.value,
     bump:{
      ticks:Number(ticks.value),
      priceSteps:priceSteps.value==='none'?null:Number(priceSteps.value),
      absoluteTolerance:absTol.value.trim(),
      deltaRelativeTolerance:deltaTol.value.trim(),
      gammaRelativeTolerance:gammaTol.value.trim(),
     },
    },
    discoveryPolicy:discovery.value,knowledgePolicy:knowledge.value,
    pageLimit:Number(pageSize.value),dispatchLimit:Number(dispatch.value),
   },
   schedule:{
    name:name.value,operation:choices.operation,dueAt,expiresAt,
    intervalSeconds:Number(interval.value),timeZone:'UTC',misfire:'run_once',overlap:'forbid',
    timeoutSeconds:Number(timeout.value),maximumAttempts:Number(attempts.value),
    profileId:null,profileVersion:null,
   },
  });
  if(version!==generation||actor!==o.identity())return;
  status.textContent='The volatility surface sweep is enrolled. Open its job row to inspect swept closes and queued fit jobs.';
  sync();
 });

 sync();
 return{
  sync,
  refresh(){dueTime.refresh();expiryTime.refresh();sync();},
  reset(){
   generation++;choices=undefined;form.reset();dueTime.clear();expiryTime.clear();
   for(const select of [session,definitions,sensitivityPolicy,priceSteps,discovery,knowledge])options(select,[]);
   status.textContent='';sync();
  },
 };
}
