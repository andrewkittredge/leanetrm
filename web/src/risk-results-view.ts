import {incompleteText} from './lifecycle-text.js';
import {renderMonteCarlo,newMonteCarloView} from './monte-carlo-risk-view.js';
import {node,table,swingRiskSamples} from './risk-report-elements.js';
import {renderJointResults,newJointView} from './joint-risk-results-view.js';
import {renderHistorical,newHistoricalView} from './historical-risk-view.js';
import {renderParametric,newParametricView} from './parametric-risk-view.js';
import {renderChart,clearChart} from './chart-view.js';
import {signOf} from './desk-model.js';
import {moved,movedTotals,movedVolTotals,optionValuation,reportPresentation,riskMetricLabelsFor,volMoved,volRiskMetricLabels,type RiskMetric,type VolRiskMetric} from './risk-results.js';
import type {RunView} from './risk-view.js';
import type {RiskFactorResult,RiskValues,VolRiskFactorResult,VolRiskValues} from './risk-report.js';
import {publicText,displayInstant} from './market-view.js';
import {amountText} from './amount-display.js';
import {valuationReason} from './valuation-status.js';
import {volShockDefaultText} from './vol-surface-definitions-model.js';

/** The same report widget is used in Risk and the Blotter. All financial amounts and their display strings come from the report. */
/** A risk amount at the selected display precision: sensitivities as factors, values and P&L as money. */
// A value at the display precision, with the backend's exact amount beneath it (D114), as the Blotter shows its figures.
const shown=(v:RiskValues,key:'base'|'upPnl'|'downPnl'|'delta'|'gamma')=>{const exact=v[key],cell=node('span',amountText(exact,key==='delta'||key==='gamma'?'factor':'money'));cell.title=exact;return cell;};
const shownVol=(v:VolRiskValues,key:'base'|'upPnl'|'downPnl'|'vega'|'relativeVega')=>{const exact=v[key]??'',cell=node('span',exact?amountText(exact,'money'):'—');if(exact)cell.title=exact;return cell;};

export function setupRiskResults(host:HTMLElement,zone:()=>string,reportUrl:(id:string)=>string=id=>location.pathname+location.search+'#risk/job/'+encodeURIComponent(id),starts:readonly {label:string;go:()=>void}[]=[]){
 let metric:RiskMetric='delta',volMetric:VolRiskMetric='sensitivity',kind:'bar'|'heatmap'='bar',current:RunView|undefined,selected:string|undefined,selectedVol:string|undefined,factorPage=0,bookPage=0,volFactorPage=0,volBookPage=0,groupKey:string|undefined,volGroupKey:string|undefined;
 const plots:HTMLElement[]=[];
 let jointState=newJointView();
 let parametricState=newParametricView(),historicalState=newHistoricalView(),monteCarloState=newMonteCarloView();
 function clear(){for(const plot of plots)clearChart(plot);plots.length=0;host.replaceChildren();}
 function detail(target:HTMLElement,factor:RiskFactorResult,labels:Record<RiskMetric,string>){
  target.replaceChildren(node('h3',factor.factor.label),node('p',`Independent ±${factor.bump} ${factor.factor.unit} shock · ${factor.factor.coordinate==='market_quote'?'Shared market factor':'Computed output'}`));
  target.append(table(['Book','Measure','Currency','Base','Up P&L','Down P&L',labels.delta,`${labels.delta} unit`,labels.gamma,`${labels.gamma} unit`],movedTotals(factor).map(t=>[t.book,t.measureLabel,t.values.currency,shown(t.values,'base'),shown(t.values,'upPnl'),shown(t.values,'downPnl'),shown(t.values,'delta'),t.values.deltaUnit,shown(t.values,'gamma'),t.values.gammaUnit])));
  if(!movedTotals(factor).length)target.append(node('p','This shock moves no book measure.'));
  const held=factor.positions.filter(p=>moved(p.values)),positions=node('details'),title=node('summary',`Positions this shock moves · ${held.length}`);positions.append(title);
  positions.append(table(['Trade','Instrument','Book','Measure','Base','Up P&L','Down P&L',labels.delta,labels.gamma,'Currency / sensitivity units'],held.map(p=>[p.tradeReference,p.instrumentReference,p.book,p.measureLabel,shown(p.values,'base'),shown(p.values,'upPnl'),shown(p.values,'downPnl'),shown(p.values,'delta'),shown(p.values,'gamma'),`${p.values.currency} · ${p.values.deltaUnit} · ${p.values.gammaUnit}`])));
  if(!factor.positions.length)positions.append(node('p','This report retains book totals only. Position detail was not requested.'));
  target.append(positions);
  const swing=swingRiskSamples(factor.positions,[['base','Base'],['up',`Up · +${factor.bump} ${factor.factor.unit}`],['down',`Down · −${factor.bump} ${factor.factor.unit}`]]);
  if(swing)target.append(swing);
 }
 function detailVol(target:HTMLElement,factor:VolRiskFactorResult){
  const isRelative=factor.basis==='relative';
  const sensKey=isRelative?'relativeVega':'vega';
  const sensLabel=isRelative?'Relative vega':'Vega';
  const shockLabel=volShockDefaultText({basis:factor.basis,amount:factor.bump});
  target.replaceChildren(
   node('h3',`${factor.label} · ${sensLabel}`),
   node('p',`Independent ${shockLabel} parallel volatility surface shock · ${isRelative?'Relative multiplicative shift (per 1% vol)':'Absolute vol-point shift (per 1 vol pt)'}`),
  );
  const totals=movedVolTotals(factor);
  target.append(table(['Book','Measure','Currency','Base','Up P&L','Down P&L',sensLabel,'Unit'],
   totals.map(t=>[t.book,t.measureLabel,t.values.currency,shownVol(t.values,'base'),shownVol(t.values,'upPnl'),shownVol(t.values,'downPnl'),shownVol(t.values,sensKey),(isRelative?t.values.relativeVegaUnit:t.values.vegaUnit)??''])));
  if(!totals.length)target.append(node('p','This volatility surface shock moves no book measure.'));
  const held=factor.positions.filter(p=>volMoved(p.values)),positions=node('details'),title=node('summary',`Positions this volatility shock moves · ${held.length}`);positions.append(title);
  positions.append(table(['Trade','Instrument','Book','Measure','Base','Up P&L','Down P&L',sensLabel,'Unit'],
   held.map(p=>[p.tradeReference,p.instrumentReference,p.book,p.measureLabel,shownVol(p.values,'base'),shownVol(p.values,'upPnl'),shownVol(p.values,'downPnl'),shownVol(p.values,sensKey),(isRelative?p.values.relativeVegaUnit:p.values.vegaUnit)??''])));
  if(!factor.positions.length)positions.append(node('p','This report retains book totals only. Position detail was not requested.'));
  target.append(positions);
 }
 // Where a page can start a report, its empty report offers those ways.
 function empty(){
  const message=node('p','No report selected. Run risk here or open a retained report from Reports and runs.');if(!starts.length)return message;
  const state=node('div'),actions=node('div');state.className='empty-state';actions.className='actions';
  for(const start of starts){const button=node('button',start.label);button.type='button';button.className='secondary';button.onclick=start.go;actions.append(button);}
  state.append(message,actions);return state;
 }
 function draw(){
  clear();if(!current){host.append(empty());return;}
  let view:ReturnType<typeof reportPresentation>;try{view=reportPresentation(current,metric,{offset:factorPage*64,limit:64},volMetric);}catch(error){const errorNode=node('p',error instanceof Error?error.message:'This report cannot be displayed.');errorNode.setAttribute('role','alert');host.append(errorNode);return;}
  const head=node('div');head.className='risk-result-heading';
  const title=view.monteCarlo?(view.monteCarlo.request.hybrid?'Hybrid Monte Carlo VaR / ES':'Monte Carlo VaR / ES'):view.historical?'Historical simulation VaR / ES':view.parametric?'Parametric VaR / ES':view.joint?.kind==='scenarios'?'Joint scenario report':view.joint?'Selected Greeks and cross-gamma':'Sensitivity report';
  if(view.unassessedDays)head.append(node('p',incompleteText(view.unassessedDays)));
  head.append(node('h3',view.state==='complete'?title:view.state==='incomplete'?title+' · incomplete coverage':view.state==='running'?'Risk run in progress':'Risk results unavailable'));
  const context=node('p');context.className='field-help';context.textContent=publicText(`${current.asOf?displayInstant(current.asOf,zone()):'Market time not recorded'}${current.context?.knownAt?` · known at ${displayInstant(current.context.knownAt,zone())}`:''} · ${current.parts.length} part${current.parts.length===1?'':'s'}`);head.append(context,node('p',current.setupText));host.append(head);
  const retained=current.parts.find(p=>p.job?.id)?.job?.id;
  if(retained){const link=node('a','Open retained report in Risk');link.href=reportUrl(retained);link.className='risk-report-link';head.append(link);}
  const status=node('div');status.className='risk-coverage';status.dataset.state=view.state;status.setAttribute('role','status');
  const pathLabel=view.monteCarlo?.hybrid?.approximate?'paths valued by the model':view.monteCarlo?.hybrid?.fallbackApplied?'full-PV paths · consented fallback':view.monteCarlo?.request.hybrid?'simulated paths':'full-PV paths';
  const sensCount=view.volatilityFactors.length
   ?(view.factors.length?`${view.factors.length} curve factors · ${view.volatilityFactors.length} volatility surface shocks`:`${view.volatilityFactors.length} volatility surface shock${view.volatilityFactors.length===1?'':'s'}`)
   :`${view.factors.length} reported factors`;
  const counted=view.monteCarlo?`${view.monteCarlo.factors.length} factor${view.monteCarlo.factors.length===1?'':'s'} · ${view.monteCarlo.result.samples} ${pathLabel}`:view.historical?`${view.historical.factors.length} factor${view.historical.factors.length===1?'':'s'} · ${view.historical.result.samples} full-PV samples`:view.parametric?`${view.parametric.result.calibration.columns.length} factors · ${view.parametric.result.calibration.samples} common changes`:view.joint?(view.joint.kind==='scenarios'?`${view.joint.samples.length} named scenarios`:`${view.joint.derivatives.length} selected derivatives`):sensCount;
  status.append(node('strong',view.state==='running'?'Waiting for every running part':`${counted} · ${view.excluded.length} excluded positions · ${view.gaps.length} unavailable parts`));
  if(!current.scope)status.append(node('p','The original book and portfolio scope is not recorded. Complete scope coverage cannot be confirmed.'));
  else head.append(node('p',`Captured scope · ${current.scope.portfolioIds.length?`${current.scope.portfolioIds.length} selected portfolio filters`:'no portfolio filter'} · ${current.scope.bookIds.length?`${current.scope.bookIds.length} selected book filters`:'all readable books at submission'} · ${current.scope.tradeIds==null?'all trades in those books':`${current.scope.tradeIds.length} selected trade${current.scope.tradeIds.length===1?'':'s'}`}. Book totals below keep their retained names.`));
  for(const line of optionValuation(current))head.append(node('p',line));
  if(view.excluded.length){const list=node('ul');for(const p of view.excluded)list.append(node('li',`${p.tradeReference} · ${valuationReason(p.reason,p.instrumentType)}`));status.append(list);}
  for(const gap of view.gaps)status.append(node('p',gap.text));host.append(status);
  if(view.monteCarlo){renderMonteCarlo(host,view.monteCarlo,monteCarloState,draw,plots);return;}
  if(view.historical){renderHistorical(host,view.historical,historicalState,draw,plots);return;}
  if(view.parametric){renderParametric(host,view.parametric,parametricState,draw,plots);return;}
  if(view.joint){renderJointResults(host,view.joint,jointState,draw,plots,view.volatilityDynamics);return;}
  if(!view.factors.length&&!view.volatilityFactors.length)return;
  const metricLabels=riskMetricLabelsFor(view.volatilityDynamics);
  function paging(label:string,page:number,size:number,total:number,set:(page:number)=>void){const bar=node('div');bar.className='risk-report-paging';for(const [text,next,disabled] of [['Previous '+label,page-1,page===0],['Next '+label,page+1,(page+1)*size>=total]] as const){const b=node('button',text);b.type='button';b.className='secondary';b.disabled=disabled;b.onclick=()=>{set(next);draw();};bar.append(b);}bar.append(node('span',`${label} ${total?page*size+1:0}–${Math.min(total,(page+1)*size)} of ${total} · display window only`));return bar;}
  if(view.factors.length){
   const controls=node('div');controls.className='risk-result-controls';
   for(const [value,label] of Object.entries(metricLabels)){const b=node('button',label);b.type='button';b.className='secondary';b.dataset.riskMetric=value;b.setAttribute('aria-pressed',String(metric===value));b.onclick=()=>{metric=value as RiskMetric;draw();};controls.append(b);}
   const chartLabel=node('label','Graphic '),chartType=node('select');chartType.setAttribute('aria-label','Risk graphic');chartType.append(new Option('Sensitivity ladder','bar'),new Option('Exposure heatmap','heatmap'));chartType.value=kind;chartType.onchange=()=>{kind=chartType.value as typeof kind;draw();};chartLabel.append(chartType);controls.append(chartLabel);host.append(controls);
   if(view.factors.length>64)host.append(paging('factors',factorPage,64,view.factors.length,page=>{factorPage=page;bookPage=0;}));
   const group=view.charts.find(c=>c.key===groupKey)??view.charts.find(c=>c.spec.series.some(s=>s.points.some(p=>p.y!==null&&signOf(p.y)!=='zero')))??view.charts[0];groupKey=group?.key;
   if(view.charts.length>1){const label=node('label','Measure and native unit '),choose=node('select');choose.setAttribute('aria-label','Risk measure and native unit');choose.append(...view.charts.map(c=>new Option(`${c.spec.title} · ${c.spec.unit}`,c.key)));choose.value=groupKey??'';choose.onchange=()=>{groupKey=choose.value;bookPage=0;draw();};label.append(choose);controls.append(label);}
   const charts=node('div');charts.className='risk-report-charts';host.append(charts);
   if(group){const {spec}=group;if(bookPage*16>=spec.series.length)bookPage=0;if(spec.series.length>16)host.append(paging('books in graphic',bookPage,16,spec.series.length,page=>{bookPage=page;}));const plot=node('div');plot.className='chart risk-result-chart';charts.append(plot);plots.push(plot);renderChart(plot,{...spec,series:spec.series.slice(bookPage*16,bookPage*16+16),kind,onSelect:factor=>selectFactor(factor)});}
   const evidence=node('details');evidence.open=true;evidence.className='risk-result-table';evidence.append(node('summary',`${metricLabels[metric]} data · choose a factor for position detail · book measures a shock leaves unchanged are not listed`));
   evidence.append(table(['Factor','Shock','Book','Measure','Value','Unit'],view.factors.slice(factorPage*64,factorPage*64+64).flatMap(f=>{
    const factorButton=()=>{const button=node('button',f.factor.label);button.type='button';button.className='text-button';button.dataset.riskFactor=f.factor.id;button.onclick=()=>selectFactor(f.factor.id);return button;};
    const totals=movedTotals(f);
    if(!totals.length)return [()=>[factorButton(),`±${f.bump} ${f.factor.unit}`,'—','Moves no book measure','','']];
    return totals.map(t=>()=>[factorButton(),`±${f.bump} ${f.factor.unit}`,t.book,t.measureLabel,shown(t.values,metric),metric==='delta'?t.values.deltaUnit:metric==='gamma'?t.values.gammaUnit:t.values.currency]);
   })));host.append(evidence);
   const selectedHost=node('section');selectedHost.className='risk-factor-detail';selectedHost.tabIndex=-1;host.append(selectedHost);
   function selectFactor(id:string){const factor=view.factors.find(f=>f.factor.id===id);if(!factor)return;selected=id;detail(selectedHost,factor,metricLabels);selectedHost.focus({preventScroll:true});selectedHost.scrollIntoView({block:'nearest'});}
   const chosen=view.factors.find(f=>f.factor.id===selected)??view.factors[0];selected=chosen.factor.id;detail(selectedHost,chosen,metricLabels);
  }
  if(view.volatilityFactors.length){
   const section=node('section');section.className='risk-vol-results';
   section.append(node('h4','Volatility surface shocks'));
   const volControls=node('div');volControls.className='risk-result-controls';
   for(const [value,label] of Object.entries(volRiskMetricLabels)){const b=node('button',label);b.type='button';b.className='secondary';b.dataset.volRiskMetric=value;b.setAttribute('aria-pressed',String(volMetric===value));b.onclick=()=>{volMetric=value as VolRiskMetric;draw();};volControls.append(b);}
   if(!view.factors.length){
    const chartLabel=node('label','Graphic '),chartType=node('select');chartType.setAttribute('aria-label','Risk graphic');chartType.append(new Option('Sensitivity ladder','bar'),new Option('Exposure heatmap','heatmap'));chartType.value=kind;chartType.onchange=()=>{kind=chartType.value as typeof kind;draw();};chartLabel.append(chartType);volControls.append(chartLabel);
   }
   const volGroup=view.volatilityCharts.find(c=>c.key===volGroupKey)??view.volatilityCharts.find(c=>c.spec.series.some(s=>s.points.some(p=>p.y!==null&&signOf(p.y)!=='zero')))??view.volatilityCharts[0];volGroupKey=volGroup?.key;
   if(view.volatilityCharts.length>1){const label=node('label','Volatility measure and unit '),choose=node('select');choose.setAttribute('aria-label','Volatility measure and native unit');choose.append(...view.volatilityCharts.map(c=>new Option(`${c.spec.title} · ${c.spec.unit}`,c.key)));choose.value=volGroupKey??'';choose.onchange=()=>{volGroupKey=choose.value;volBookPage=0;draw();};label.append(choose);volControls.append(label);}
   section.append(volControls);
   if(view.volatilityFactors.length>64)section.append(paging('volatility shocks',volFactorPage,64,view.volatilityFactors.length,page=>{volFactorPage=page;volBookPage=0;}));
   const volCharts=node('div');volCharts.className='risk-report-charts';section.append(volCharts);
   if(volGroup){const {spec}=volGroup;if(volBookPage*16>=spec.series.length)volBookPage=0;if(spec.series.length>16)section.append(paging('books in volatility graphic',volBookPage,16,spec.series.length,page=>{volBookPage=page;}));const plot=node('div');plot.className='chart risk-result-chart';volCharts.append(plot);plots.push(plot);renderChart(plot,{...spec,series:spec.series.slice(volBookPage*16,volBookPage*16+16),kind,onSelect:id=>selectVolFactor(id)});}
   const volEvidence=node('details');volEvidence.open=true;volEvidence.className='risk-vol-result-table';volEvidence.append(node('summary',`${volRiskMetricLabels[volMetric]} data · choose a volatility shock for position detail · absolute vega and relative vega remain separate`));
   volEvidence.append(table(['Surface','Basis','Shock','Book','Measure','Value','Unit'],view.volatilityFactors.slice(volFactorPage*64,volFactorPage*64+64).flatMap(f=>{
    const isRelative=f.basis==='relative';
    const shockLabel=volShockDefaultText({basis:f.basis,amount:f.bump});
    const basisLabel=isRelative?'Relative (relative vega)':'Absolute (vega)';
    const factorButton=()=>{const button=node('button',f.label);button.type='button';button.className='text-button';button.dataset.riskVolFactor=f.id;button.onclick=()=>selectVolFactor(f.id);return button;};
    const totals=movedVolTotals(f);
    if(!totals.length)return [()=>[factorButton(),basisLabel,shockLabel,'—','Moves no book measure','','']];
    return totals.map(t=>{
     const key=volMetric==='sensitivity'?(isRelative?'relativeVega':'vega'):volMetric;
     const unit=volMetric==='sensitivity'?((isRelative?t.values.relativeVegaUnit:t.values.vegaUnit)??''):t.values.currency;
     return ()=>[factorButton(),basisLabel,shockLabel,t.book,t.measureLabel,shownVol(t.values,key),unit];
    });
   })));section.append(volEvidence);
   const selectedVolHost=node('section');selectedVolHost.className='risk-vol-factor-detail';selectedVolHost.tabIndex=-1;section.append(selectedVolHost);
   function selectVolFactor(id:string){const factor=view.volatilityFactors.find(f=>f.id===id);if(!factor)return;selectedVol=id;detailVol(selectedVolHost,factor);selectedVolHost.focus({preventScroll:true});selectedVolHost.scrollIntoView({block:'nearest'});}
   const chosenVol=view.volatilityFactors.find(f=>f.id===selectedVol)??view.volatilityFactors[0];selectedVol=chosenVol.id;detailVol(selectedVolHost,chosenVol);
   host.append(section);
  }
 }
 return {show(run:RunView|undefined){if(current?.key!==run?.key){factorPage=0;bookPage=0;volFactorPage=0;volBookPage=0;jointState=newJointView();parametricState=newParametricView();historicalState=newHistoricalView();monteCarloState=newMonteCarloView();}current=run;draw();},reset(){current=undefined;selected=undefined;selectedVol=undefined;factorPage=0;bookPage=0;volFactorPage=0;volBookPage=0;jointState=newJointView();parametricState=newParametricView();historicalState=newHistoricalView();monteCarloState=newMonteCarloView();clear();},refresh:draw};
}

/** Namespace a second instance of the existing run editor; labels and status references continue to point to their own controls. */
export function copyRiskEditor(host:HTMLElement,prefix:string){
 const source=document.getElementById('risk-report');if(!source)throw Error('The risk editor is unavailable. Refresh the page.');
 const clone=source.cloneNode(true) as HTMLElement;
 for(const element of [clone,...clone.querySelectorAll<HTMLElement>('[id]')])element.id=prefix+element.id;
 for(const element of clone.querySelectorAll<HTMLElement>('[for],[aria-describedby],[aria-labelledby]'))for(const attribute of ['for','aria-describedby','aria-labelledby']){
  const value=element.getAttribute(attribute);if(value)element.setAttribute(attribute,value.split(' ').map(id=>prefix+id).join(' '));
 }
 const diagnostic=document.createElement('details'),summary=document.createElement('summary');summary.textContent='Calculation diagnostics';diagnostic.append(summary,clone.querySelector('#'+prefix+'risk-work')!);clone.append(diagnostic);
 host.append(clone);
}
