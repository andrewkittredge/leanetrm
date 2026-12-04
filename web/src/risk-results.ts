import {validateMonteCarlo,type MonteCarloView} from './monte-carlo-risk.js';
import type {ChartSpec} from './chart-view.js';
import {riskDeltaLabel,riskGammaLabel,sensitivityFactors,sensitivityVolatilityFactors,validateDynamicsMeasures,type RiskFactorResult,type RiskSensitivityReport,type ExcludedPosition,type VolRiskFactorResult,type VolRiskValues} from './risk-report.js';
import type {RunView,RiskJob} from './risk-view.js';
import {runExclusions,runGaps,type RunGap} from './risk-lens.js';
import {sameRiskScope,sameTradeSelection,type RiskScope} from './risk-scope.js';
import {validateJoint,jointCharts,type JointReport} from './joint-risk.js';
import {validateHistorical,type HistoricalView} from './historical-risk.js';
import {validateParametric,type ParametricView} from './parametric-risk.js';
import {volShockDefaultText} from './vol-surface-definitions-model.js';

export type RiskMetric='delta'|'gamma'|'upPnl'|'downPnl';
export type VolRiskMetric='sensitivity'|'upPnl'|'downPnl';
export const riskMetricLabels:Record<RiskMetric,string>={delta:'Delta',gamma:'Gamma',upPnl:'Up P&L',downPnl:'Down P&L'};
export function riskMetricLabelsFor(volatilityDynamics?:string|null):Record<RiskMetric,string>{
 return {delta:riskDeltaLabel(volatilityDynamics),gamma:riskGammaLabel(volatilityDynamics),upPnl:'Up P&L',downPnl:'Down P&L'};
}
export const volRiskMetricLabels:Record<VolRiskMetric,string>={sensitivity:'Vega / Relative vega',upPnl:'Up P&L',downPnl:'Down P&L'};
export type ReportPresentation={state:'complete'|'incomplete'|'running'|'unavailable';unassessedDays:number;excluded:ExcludedPosition[];gaps:RunGap[];
 volatilityDynamics?:string|null;
 factors:RiskSensitivityReport['factors'];charts:{key:string;spec:ChartSpec}[];
 volatilityFactors:VolRiskFactorResult[];volatilityCharts:{key:string;spec:ChartSpec}[];
 joint?:JointReport;parametric?:ParametricView;historical?:HistoricalView;monteCarlo?:MonteCarloView};
const canonical=(value:unknown):string=>JSON.stringify(value,(_key,v)=>v&&typeof v==='object'&&!Array.isArray(v)?Object.fromEntries(Object.entries(v).sort(([a],[b])=>a.localeCompare(b))):v);

// The book measures a factor moves: a total whose delta, gamma and up and down P&L are all exactly zero is left out of rows and graphics.
const zero=(exact:string)=>/^-?0+(?:\.0+)?(?:\/\d+)?$/.test(exact);
export const moved=(v:{delta:string;gamma:string;upPnl:string;downPnl:string})=>![v.delta,v.gamma,v.upPnl,v.downPnl].every(zero);
export const movedTotals=(f:Pick<RiskFactorResult,'totals'>)=>f.totals.filter(t=>moved(t.values));
export const volMoved=(v:VolRiskValues)=>![v.vega,v.relativeVega,v.upPnl,v.downPnl].filter((x):x is string=>x!==undefined).every(zero);
export const movedVolTotals=(f:Pick<VolRiskFactorResult,'totals'>)=>f.totals.filter(t=>volMoved(t.values));
/** Presentation of server values only. Factors overlap; there is deliberately no sum across rows or report parts. */
export function reportPresentation(run:RunView,metric:RiskMetric,window?:{offset:number;limit:number},volMetric?:VolRiskMetric):ReportPresentation{
 const gaps=runGaps(run),empty={unassessedDays:0,excluded:[],gaps,factors:[],charts:[],volatilityFactors:[],volatilityCharts:[]};
 if(run.running)return {state:'running',...empty};
 const reports=run.parts.flatMap(p=>p.report?[p.report]:[]);
 if(!reports.length)return {state:'unavailable',...empty};
 const first=reports[0];
 if(reports.some(r=>!sameTradeSelection(r.tradeIds,first.tradeIds))||run.scope&&reports.some(r=>!sameTradeSelection(r.tradeIds,run.scope!.tradeIds)))
  throw Error('The report parts do not match the run’s selected trades. Their trade scope cannot be displayed together.');
 if(reports.some(r=>r.context.contextId!==run.context?.contextId||r.snapshotId!==first.snapshotId||canonical(r.scenario)!==canonical(first.scenario)))
  throw Error('The report parts do not share one retained context, close and scenario. Their results cannot be displayed together.');
 for(const r of reports)validateDynamicsMeasures(r);
 const dynamicsSet=new Set(reports.map(r=>r.volatilityDynamics??null));
 if(dynamicsSet.size!==1)
  throw Error('The report parts do not share one option volatility dynamics model. Their results cannot be displayed together.');
 const volatilityDynamics=first.volatilityDynamics??null;
 const metricLabels=riskMetricLabelsFor(volatilityDynamics);
 const counts=reports.map(report=>report.unassessedDays??0);
 if(counts.some(count=>!Number.isSafeInteger(count)||count<0)||new Set(counts).size!==1||reports.some((report,n)=>report.incomplete!==undefined&&report.incomplete!==(counts[n]>0)))
  throw Error('The report parts do not agree on unassessed-day coverage.');
 const unassessedDays=counts[0],excluded=runExclusions(reports);
 if(reports.some(r=>r.monteCarlo)){
  if(reports.length!==1||run.parts.length!==1||!first.monteCarlo)throw Error('A Monte Carlo report is one complete job and cannot be combined as sensitivity parts.');
  const monteCarlo=validateMonteCarlo(first as Parameters<typeof validateMonteCarlo>[0]);
  return {state:gaps.length||excluded.length||unassessedDays>0||!run.scope?'incomplete':monteCarlo.result.available?'complete':'unavailable',unassessedDays,excluded,gaps,volatilityDynamics,factors:[],charts:[],volatilityFactors:[],volatilityCharts:[],monteCarlo};
 }
 if(reports.some(r=>r.historical)){
  if(reports.length!==1||run.parts.length!==1||!first.historical)throw Error('A historical report is one complete job and cannot be combined as sensitivity parts.');
  const historical=validateHistorical(first as Parameters<typeof validateHistorical>[0]);
  return {state:gaps.length||excluded.length||unassessedDays>0||!run.scope?'incomplete':historical.result.available?'complete':'unavailable',unassessedDays,excluded,gaps,volatilityDynamics,factors:[],charts:[],volatilityFactors:[],volatilityCharts:[],historical};
 }
 if(reports.some(r=>r.parametric)){
  if(reports.length!==1||run.parts.length!==1||!first.parametric)throw Error('A parametric report is one complete job and cannot be combined as sensitivity parts.');
  const parametric=validateParametric(first as Parameters<typeof validateParametric>[0]);
  return {state:gaps.length||excluded.length||unassessedDays>0||!run.scope?'incomplete':parametric.result.available?'complete':'unavailable',unassessedDays,excluded,gaps,volatilityDynamics,factors:[],charts:[],volatilityFactors:[],volatilityCharts:[],parametric};
 }
 if(reports.some(r=>r.joint)){
  if(reports.length!==1||run.parts.length!==1)throw Error('A joint report is one complete job and cannot be combined as sensitivity parts.');
  const joint=validateJoint(first);
  return {state:gaps.length||excluded.length||unassessedDays>0||!run.scope?'incomplete':'complete',unassessedDays,excluded,gaps,volatilityDynamics,factors:[],volatilityFactors:[],volatilityCharts:[],joint,charts:jointCharts(joint,joint.kind==='scenarios'?'loss':metric==='gamma'?'gamma':'delta',volatilityDynamics)};
 }
 const factors=reports.flatMap(sensitivityFactors);
 if(new Set(factors.map(f=>f.factor.id)).size!==factors.length)throw Error('This run states a factor more than once. Its results cannot be displayed together.');
 const volatilityFactors=reports.flatMap(sensitivityVolatilityFactors);
 if(new Set(volatilityFactors.map(f=>f.id)).size!==volatilityFactors.length)throw Error('This run states a volatility factor more than once. Its results cannot be displayed together.');
 const groups=new Map<string,{unit:string;measure:string;coordinate:string;books:Map<string,{name:string;values:Map<string,{exact:string;text:string}>}>}>();
 const drawn=window?factors.slice(window.offset,window.offset+window.limit):factors;
 for(const f of drawn){
  const seen=new Set<string>();
  for(const total of movedTotals(f)){
   const v=total.values,unit=metric==='delta'?v.deltaUnit:metric==='gamma'?v.gammaUnit:v.currency;
   const key=canonical([total.measure,v.currencyReference,unit,f.factor.coordinate]);
   const group=groups.get(key)??{unit,measure:total.measureLabel,coordinate:f.factor.coordinate,books:new Map()};groups.set(key,group);
   if(seen.has(key+'\0'+total.bookId))throw Error('A factor states the same book total twice. Its results cannot be displayed.');
   seen.add(key+'\0'+total.bookId);
   const book=group.books.get(total.bookId)??{name:total.book,values:new Map()};group.books.set(total.bookId,book);
   book.values.set(f.factor.id,{exact:v[metric],text:v.display[metric]});
  }
 }
 const charts=[...groups].map(([key,g])=>({key,spec:{title:`${metricLabels[metric]} · ${g.measure} · ${g.coordinate==='market_quote'?'Market factors':'Computed outputs'}`,
  subtitle:'Each row is an independent shock. Overlapping exposures are not added.',axis:'category',categoryTitle:'Shocked factor',unit:g.unit,kind:'bar',
  series:[...g.books].map(([id,b])=>({id,name:b.name,points:drawn.filter(f=>f.factor.coordinate===g.coordinate&&[...g.books.values()].some(book=>book.values.has(f.factor.id))).map(f=>({
   x:f.factor.id,label:`${f.factor.label} · ±${f.bump} ${f.factor.unit}`,y:b.values.get(f.factor.id)?.exact??null,text:b.values.get(f.factor.id)?.text,
  }))}))} satisfies ChartSpec}));
 const activeVolMetric:VolRiskMetric=volMetric??(metric==='upPnl'||metric==='downPnl'?metric:'sensitivity');
 const volGroups=new Map<string,{unit:string;measure:string;basis:'absolute'|'relative';titlePrefix:string;books:Map<string,{name:string;values:Map<string,{exact:string;text:string}>}>}>();
 for(const f of volatilityFactors){
  if(!(f.basis==='absolute'&&f.measure==='vega'||f.basis==='relative'&&f.measure==='relativeVega'))
   throw Error('The report states an inconsistent volatility shock basis and measure.');
  const seen=new Set<string>();
  for(const total of movedVolTotals(f)){
   const v=total.values;
   const exact=activeVolMetric==='sensitivity'?(f.basis==='relative'?v.relativeVega:v.vega):v[activeVolMetric];
   const text=activeVolMetric==='sensitivity'?(f.basis==='relative'?v.display.relativeVega:v.display.vega):v.display[activeVolMetric];
   const unit=activeVolMetric==='sensitivity'?(f.basis==='relative'?v.relativeVegaUnit:v.vegaUnit):v.currency;
   if(exact===undefined||text===undefined||!unit)throw Error('The volatility factor report is missing its stated sensitivity or unit.');
   const titlePrefix=activeVolMetric==='sensitivity'?(f.basis==='relative'?'Relative vega':'Vega'):metricLabels[activeVolMetric];
   const key=canonical([total.measure,v.currencyReference,unit,f.basis,f.measure]);
   const group=volGroups.get(key)??{unit,measure:total.measureLabel,basis:f.basis,titlePrefix,books:new Map()};volGroups.set(key,group);
   if(seen.has(key+'\0'+total.bookId))throw Error('A volatility factor states the same book total twice. Its results cannot be displayed.');
   seen.add(key+'\0'+total.bookId);
   const book=group.books.get(total.bookId)??{name:total.book,values:new Map()};group.books.set(total.bookId,book);
   book.values.set(f.id,{exact,text});
  }
 }
 const volatilityCharts=[...volGroups].map(([key,g])=>({key,spec:{title:`${g.titlePrefix} · ${g.measure} · ${g.basis==='relative'?'Relative surface shocks':'Absolute surface shocks'}`,
  subtitle:'Each row is an independent volatility surface shock. Absolute vega and relative vega are never combined.',axis:'category',categoryTitle:'Volatility surface shock',unit:g.unit,kind:'bar',
  series:[...g.books].map(([id,b])=>({id,name:b.name,points:volatilityFactors.filter(f=>f.basis===g.basis&&[...g.books.values()].some(book=>book.values.has(f.id))).map(f=>({
   x:f.id,label:`${f.label} · ${volShockDefaultText({basis:f.basis,amount:f.bump})}`,y:b.values.get(f.id)?.exact??null,text:b.values.get(f.id)?.text,
  }))}))} satisfies ChartSpec}));
 return {state:gaps.length||excluded.length||unassessedDays>0||!run.scope?'incomplete':'complete',unassessedDays,excluded,gaps,volatilityDynamics,factors,charts,volatilityFactors,volatilityCharts};
}

/**
 * The option valuation policy a run's reports were valued under, in the backend's own identifiers: one line for each distinct policy and
 * none for a run that values no option. A report states that it values options by their scenario policy or their calibrations. One
 * that does so without stating its selected policy in full says so: nothing stands in for it.
 */
export function optionValuation(run:RunView):string[]{
 return [...new Set(run.parts.flatMap(p=>{
  const report=p.report;
  if(!report||report.scenarioPolicy==null&&!report.optionCalibrations?.length)return [];
  const {numericalPolicy,scenarioPolicy,calibrationFallback,observationRole,european}=report.inputs?.pricingPolicy?.futuresOptions??{};
  const stated=(...members:unknown[])=>members.every(member=>typeof member==='string'&&member);
  // A policy may also name the model of European series. Where it does, that member is stated in full or the policy is not recorded.
  if(!stated(numericalPolicy,scenarioPolicy,calibrationFallback,observationRole)||european!=null&&!stated(european.numericalPolicy,european.calibrationFallback))
   return ['Option valuation policy not recorded'];
  const surfaces=(report.optionCalibrations??[]).flatMap(entry=>{
   if(!entry||typeof entry!=='object'||!('surface' in entry))return [];
   const s=(entry as {surface?:unknown}).surface;
   return s&&typeof s==='object'&&typeof (s as {surfaceRevisionId?:unknown}).surfaceRevisionId==='string'
    ?[(s as {surfaceRevisionId:string}).surfaceRevisionId]:[];
  });
  const surfaceNote=scenarioPolicy==='vol_surface_bound_v1'&&surfaces.length
   ?` · bound surface: ${surfaces.length} series across ${new Set(surfaces).size} surface revision${new Set(surfaces).size===1?'':'s'}`:'';
  const dynamicsNote=report.volatilityDynamics?` · volatility dynamics ${report.volatilityDynamics}`:'';
  return [`Option valuation · numerical policy ${numericalPolicy} · scenario policy ${scenarioPolicy} · calibration fallback ${calibrationFallback} · observation role ${observationRole}`+
   (european==null?'':` · European series: numerical policy ${european.numericalPolicy} · calibration fallback ${european.calibrationFallback}`)+surfaceNote+dynamicsNote];
 }))];
}

type Scope=RiskScope;
/** Only complete, consistently identified recent runs are candidates; a bounded list is never proof that an absent part completed. */
export function recentCompletedRuns(jobs:readonly RiskJob[],scope:Scope,asOf:string):RiskJob[]{
 const matching=(j:RiskJob)=>j.state==='completed'&&j.asOf===asOf&&!!j.scope&&sameRiskScope(j.scope,scope);
 const grouped=new Map<string,RiskJob[]>();
 for(const job of jobs){const key=job.run?'run:'+job.run.id:job.id;const group=grouped.get(key)??[];group.push(job);grouped.set(key,group);}
 return [...grouped.values()].flatMap(parts=>{
  if(parts.some(j=>!matching(j)))return [];
  const first=parts[0],count=first.run?.parts??1;
  if(parts.length!==count||new Set(parts.map(j=>j.run?.part??1)).size!==count||parts.some(j=>(j.run?.parts??1)!==count||j.context?.contextId!==first.context?.contextId||!j.context?.contextId))return [];
  if(parts.some(j=>j.run&&(j.run.part<1||j.run.part>count)))return [];
  return [{...first,finishedAt:parts.flatMap(j=>j.finishedAt?[j.finishedAt]:[]).sort().at(-1)}];
 }).sort((a,b)=>(b.finishedAt??'').localeCompare(a.finishedAt??'')||a.id.localeCompare(b.id));
}
/**
 * A retained run opens as a scope's current report only when it was valued at the selected close and under the pricing policy the risk
 * catalog states, which the backend says of each job it reads in full. A job that does not say so is not assumed to have been.
 */
export const opensAsCurrent=(job:RiskJob,snapshotId:string,pricingPolicyId?:string):boolean=>job.result?.snapshotId===snapshotId&&
 (pricingPolicyId===undefined?job.underStatedPricingPolicy===true:job.statedPricingPolicyId===pricingPolicyId);
export function riskAddress(hash:string):string|undefined{
 return /^#risk\/job\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})$/i.exec(hash)?.[1];
}
export function riskReportAddress(id:string,where:{hosted:boolean;example:string}):string{
 if(!riskAddress('#risk/job/'+id)||!['baseline','exchange'].includes(where.example))throw Error('The retained report address is invalid.');
 return (where.hosted?'/app':'/')+(where.example==='exchange'?'?example=exchange':'')+'#risk/job/'+id;
}
