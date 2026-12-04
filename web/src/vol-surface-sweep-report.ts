import {displayName,friendly} from './market-view.js';
import {renderRegularTable} from './regular-table.js';

const dispatchReasons:Readonly<Record<string,string>>={
 dispatch_limit:'Page dispatch limit reached',
 vol_surface_shock_default_required:'Surface definition has no active default volatility shock at this close',
 vol_surface_shock_default_stale:'Active default volatility shock changed before queueing',
 vol_surface_shock_default_mismatch:'Sensitivity volatility bump did not match active shock default',
 vol_surface_shock_default_source:'Surface definition shock default is unavailable or not visible at this close',
 vol_surface_definition_required:'Surface definition identity was missing or invalid',
 vol_surface_definition_source:'Surface definition is not published or visible at this close',
 vol_surface_definition_mismatch:'Surface definition does not match the close reference product or solver',
 vol_surface_product:'Option product is unavailable in this close revision',
 vol_surface_context:'Close market or trading context was unavailable for this fit',
 vol_surface_input:'Volatility surface fit inputs did not match the close or sensitivity contract',
 option_sensitivity_policy:'Option sensitivity selection is unsupported for this close',
 option_terms:'Option contract terms are incomplete or unsupported at this close',
 market_inputs_missing:'Required option or underlying market observations are missing at this close',
 pnl_factor_bump:'Configured option sensitivity bump settings are invalid',
};

const element=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string)=>{
 const node=document.createElement(tag);
 if(text!==undefined)node.textContent=text;
 return node;
};

type SweepDispatch={
 definitionId:string;definitionVersion:number;code:string;name:string;product:string;model:string;
 state:string;reason:string|null;riskJobId:string|null;riskJobState:string|null;riskJobError:string|null;surfaceRevisionId:string|null;
};
type SweepScan={
 runId:string;closeId:string|null;businessDate:string|null;items:number;dispatched:number;
 backpressure:boolean;more:boolean;recordedAt:string;dispatches:SweepDispatch[];
};
type SweepTarget={id:string;version:number;code:string;name:string;product:string;model:string;solverPolicy:string};
type SweepReport={
 job:{id:string;name:string;state:string};
 enrollmentId:string;enrollmentRevision:number;
 source:{session:string;from:string;to:string;pageLimit:number;dispatchLimit:number};
 targets:SweepTarget[];
 sweptThrough:{id:string;businessDate:string;at:string}|null;
 inProgress:string|null;
 scans:SweepScan[];
};

export function setupVolSurfaceSweepReport(host:HTMLElement,o:{
 api:<T>(path:string,body?:unknown)=>Promise<T>;
 busy:()=>boolean;identity:()=>string;instant:(at:string)=>string;
}){
 let generation=0,report:SweepReport|undefined;

 function draw(){
  host.replaceChildren();host.hidden=!report;if(!report)return;
  host.append(
   element('h3',displayName(report.job.name)),
   element('p',`Volatility surface close sweep · Revision ${report.enrollmentRevision} · ${friendly(report.job.state)}`),
   element('p',`Session ${friendly(report.source.session)} · business days ${report.source.from} to ${report.source.to} (end not included) · ${report.targets.length} published surface ${report.targets.length===1?'definition':'definitions'}`),
   element('p',report.inProgress?'A close is being swept.':report.sweptThrough?`Last close swept: business day ${report.sweptThrough.businessDate} (${o.instant(report.sweptThrough.at)}).`:'No close has been swept yet.'),
  );
  const table=element('div');host.append(table);
  const rows=report.scans.flatMap(scan=>scan.dispatches.length
   ?scan.dispatches.map(d=>[
    scan.businessDate??'',
    o.instant(scan.recordedAt),
    `${displayName(d.name)} · Version ${d.definitionVersion}`,
    friendly(d.product),
    friendly(d.state),
    d.riskJobState?friendly(d.riskJobState)+(d.riskJobError?' · '+friendly(d.riskJobError):''):'',
    d.surfaceRevisionId?'Published':'',
    d.reason?(Object.hasOwn(dispatchReasons,d.reason)?dispatchReasons[d.reason]:friendly(d.reason)):'',
   ])
   :[[scan.businessDate??'',o.instant(scan.recordedAt),scan.more?'Close or context changed; retrying':'No waiting close in force','',scan.more?'Retry scheduled':'Idle','','','']]);
  renderRegularTable(
   table,'vol-surface-sweep',o.identity(),
   ['Business day','Scan recorded','Surface definition','Product','Dispatch','Fit job','Surface','Details'],
   rows,[],o.busy,
  );
  host.append(element('p','Each queued row is a standard volatility surface fit job executed by the risk worker. Replacement closes trigger a fresh fit without overwriting prior revisions.'));
 }

 return{
  async load(id:string){
   const version=++generation,actor=o.identity();
   const value=await o.api<SweepReport>('jobs/vol-surface-sweeps/'+encodeURIComponent(id));
   if(version!==generation||actor!==o.identity())return;
   if(value?.job?.id!==id||!value.source||!Array.isArray(value.targets)||!Array.isArray(value.scans)||!value.scans.every(s=>Array.isArray(s.dispatches)))
    throw Error('The volatility surface sweep report was incomplete. Refresh Jobs.');
   report=value;draw();
  },
  reset(){generation++;report=undefined;host.replaceChildren();host.hidden=true;},
  refresh:draw,
 };
}
