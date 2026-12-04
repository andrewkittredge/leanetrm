import type {SwingRiskSample} from './risk-report-elements.js';
import type {MonteCarloView} from './monte-carlo-risk.js';
import type {ProjectionPolicyReceipt} from './projection-policy.js';
import type {ValuationReason} from './valuation-status.js';
import type {JointReport} from './joint-risk.js';
import type {HistoricalView} from './historical-risk.js';
import type {ParametricView} from './parametric-risk.js';

export type RiskAmounts={base:string;up:string;down:string;upPnl:string;downPnl:string;delta:string;gamma:string};
export type RiskValues=RiskAmounts&{display:RiskAmounts;currency:string;currencyReference:import('./desk-model.js').Reference;deltaUnit:string;gammaUnit:string};
export type RiskTotal={bookId:string;book:string;measure:string;measureLabel:string;values:RiskValues};
/**
 * A shocked factor as a report states it: the catalog's target, by its id and label, in its own price unit, with the curves it belongs to
 * and, for a contract quote, the delivery period it covers.
 */
export type RiskFactor={id:string;label:string;coordinate:string;kind:string;unit:string;priceUnit:import('./financial-provenance.js').PriceUnitReference;curves:string[];deliveryFrom:string|null;deliveryTo:string|null};
/** A position a run leaves out because its base close cannot value it (D220), with the book it is held in. */
export type ExcludedPosition={tradeId:string;bindingId:string;bookId:string;tradeReference:string;instrumentType:string;reason:ValuationReason};
/** A holding's results under one factor: a position is named by its trade and binding. */
export type RiskPosition={tradeId:string;bindingId:string;bookId:string;book:string;tradeReference:string;instrumentReference:string;instrumentType:string;
  measure:string;measureLabel:string;values:RiskValues;swingRights?:Record<'base'|'up'|'down',SwingRiskSample[]>};

/** The option valuation a run's request selected, as the run states it among its inputs. */
export type OptionValuationPolicy={observationRole:string;numericalPolicy:string;scenarioPolicy:string;calibrationFallback:string;
  /** The model of European series, where the policy names one; the other model members govern American series. */
  european?:{numericalPolicy:string;calibrationFallback:string}|null};
export type PricerCallWork={unitPricerCalls:number;preparationUnitPricerCalls?:number;totalUnitPricerCalls?:number};
export function validPricerCalls(work:PricerCallWork){
 const count=(n:unknown)=>typeof n==='number'&&Number.isSafeInteger(n)&&n>=0;
 return !!work&&count(work.unitPricerCalls)&&(
  !('totalUnitPricerCalls' in work)&&!('preparationUnitPricerCalls' in work)||
  count(work.totalUnitPricerCalls)&&count(work.preparationUnitPricerCalls));
}
export function requirePricerCalls(work:PricerCallWork){
 if(!validPricerCalls(work))throw Error('The risk work receipt has incomplete pricer call counts.');
}
export function pricerCallText(work:PricerCallWork,label=''){
 requirePricerCalls(work);
 const calls=work.totalUnitPricerCalls??work.unitPricerCalls;
 return `${calls}${label?' '+label:''}${work.preparationUnitPricerCalls?' ('+work.preparationUnitPricerCalls+' in preparation)':''}`;
}
export type RiskWorkReport={heldInstruments:number;work:PricerCallWork&{positionCount:number;uniqueValuations:number;scenarioCount:number;preparationScenarioCount:number;rebuiltCurveNodes:number;reusedCurveNodes:number;repeatedInstrumentReferences:number;quantityApplications:number};connectedScenarios:{definitions:{revisionId:string};work:{evaluatedNodes:number;reusedReads:number;affectedNodes:number;traversedAffectedEdges:number};preparation:{sourceCompilations:number;declaredSourceNodes:number}}[]};
/**
 * A portfolio risk report: each factor's results by book and by holding, and the positions the run leaves out. An earlier job's
 * result can lack its list of those positions, which is refused when it is shown, never read as leaving out none.
 */
type ReportBase=RiskWorkReport&{unassessedDays?:number;incomplete?:boolean;projectionPolicies:ProjectionPolicyReceipt[];displayPolicy:unknown;scenario:{depth:number;isBase:boolean};context:{contextId:string};snapshotId:string;tradeIds?:string[]|null;
  detail?:string;inputs?:{positions:{tradeId:string;bindingId:string;bookId:string;measure:string}[];markets:{definitions:{revisionId:string}}[];pricingPolicy?:{futuresOptions?:Partial<OptionValuationPolicy>|null}};
  excludedPositions?:ExcludedPosition[];scenarioPolicy?:string|null;volatilityDynamics?:string|null;deltaMeasure?:string|null;gammaMeasure?:string|null;mixedGammaMeasure?:string|null;optionCalibrations?:unknown[]};
export function volatilityDynamicsLabel(dynamics:string):string{
 if(dynamics==='sticky_moneyness_model_v1')return 'Sticky moneyness (model v1)';
 if(dynamics==='sticky_strike_v1')return 'Sticky strike (v1)';
 throw Error(`Unsupported option volatility dynamics '${dynamics}'.`);
}
export function riskDeltaLabel(dynamics?:string|null):string{
 if(dynamics==null||dynamics==='')return 'Delta';
 if(dynamics==='sticky_moneyness_model_v1')return 'Sticky-moneyness delta';
 if(dynamics==='sticky_strike_v1')return 'Sticky-strike delta';
 throw Error(`Unsupported option volatility dynamics '${dynamics}'.`);
}
export function riskGammaLabel(dynamics?:string|null):string{
 if(dynamics==null||dynamics==='')return 'Gamma';
 if(dynamics==='sticky_moneyness_model_v1')return 'Sticky-moneyness gamma';
 if(dynamics==='sticky_strike_v1')return 'Sticky-strike gamma';
 throw Error(`Unsupported option volatility dynamics '${dynamics}'.`);
}
export function riskMixedGammaLabel(dynamics?:string|null):string{
 if(dynamics==null||dynamics==='')return 'Cross-gamma';
 if(dynamics==='sticky_moneyness_model_v1')return 'Sticky-moneyness cross-gamma';
 if(dynamics==='sticky_strike_v1')return 'Sticky-strike cross-gamma';
 throw Error(`Unsupported option volatility dynamics '${dynamics}'.`);
}
export function validateDynamicsMeasures(report:Pick<ReportBase,'volatilityDynamics'|'deltaMeasure'|'gammaMeasure'|'mixedGammaMeasure'>):void{
 const d=report.volatilityDynamics??null;
 if(d!==null)volatilityDynamicsLabel(d);
 const expected=d==='sticky_moneyness_model_v1'
  ?{delta:'sticky_moneyness_delta',gamma:'sticky_moneyness_gamma',mixed:'sticky_moneyness_mixed_gamma'}
  :d==='sticky_strike_v1'
   ?{delta:'sticky_strike_delta',gamma:'sticky_strike_gamma',mixed:'sticky_strike_mixed_gamma'}
   :{delta:'delta',gamma:'gamma',mixed:'mixed_gamma'};
 if(report.deltaMeasure&&report.deltaMeasure!==expected.delta||
    report.gammaMeasure&&report.gammaMeasure!==expected.gamma||
    report.mixedGammaMeasure&&report.mixedGammaMeasure!==expected.mixed)
  throw Error('The risk report Greek measures do not match its option volatility dynamics.');
}
export type RiskFactorResult={factor:RiskFactor;bump:string;totals:RiskTotal[];positions:RiskPosition[]};
export type VolRiskAmounts={base:string;up:string;down:string;upPnl:string;downPnl:string;vega?:string;relativeVega?:string};
export type VolRiskValues=VolRiskAmounts&{display:VolRiskAmounts;currency:string;currencyReference:import('./desk-model.js').Reference;vegaUnit?:string;relativeVegaUnit?:string};
export type VolRiskTotal={unassessedDays?:number;incomplete?:boolean;bookId:string;book:string;measure:string;measureLabel:string;values:VolRiskValues};
export type VolRiskPosition={unassessedDays?:number;incomplete?:boolean;tradeId:string;bindingId:string;bookId:string;book:string;tradeReference:string;instrumentReference:string;instrumentType:string;
  measure:string;measureLabel:string;values:VolRiskValues;calibrationMode?:string};
export type VolRiskFactorResult={
 id:string;label:string;
 target:{definitionRevisionId:string;product:{referenceCatalogId:string;referenceRevisionId:string;code:string}};
 surfaceRevisionId:string;productCode:string;productName:string;
 basis:'absolute'|'relative';measure:'vega'|'relativeVega';bump:string;bumpConvention:string;
 totals:VolRiskTotal[];positions:VolRiskPosition[];
};
export type RiskSensitivityReport=ReportBase&{monteCarlo?:undefined;joint?:undefined;parametric?:undefined;historical?:undefined;factors:RiskFactorResult[];volatilityFactors?:VolRiskFactorResult[]};
export type RiskReport=RiskSensitivityReport|(ReportBase&{monteCarlo?:undefined;joint:JointReport;parametric?:undefined;historical?:undefined;factors?:never;volatilityFactors?:never})|(ReportBase&{monteCarlo?:undefined;parametric:ParametricView;joint?:undefined;historical?:undefined;factors?:never;volatilityFactors?:never})|(ReportBase&{monteCarlo?:undefined;historical:HistoricalView;parametric?:undefined;joint?:undefined;factors?:never;volatilityFactors?:never})|(ReportBase&{monteCarlo:MonteCarloView;historical?:undefined;parametric?:undefined;joint?:undefined;factors?:never;volatilityFactors?:never});
export function sensitivityFactors(report:{factors?:RiskFactorResult[];joint?:unknown;parametric?:unknown;historical?:unknown;monteCarlo?:unknown}):RiskFactorResult[]{
 if(report.monteCarlo||report.joint||report.parametric||report.historical||!Array.isArray(report.factors))throw Error('This report is not an independent sensitivity report. Open its complete scenario, Greek or statistical report.');
 return report.factors;
}
export function sensitivityVolatilityFactors(report:{volatilityFactors?:VolRiskFactorResult[];joint?:unknown;parametric?:unknown;historical?:unknown;monteCarlo?:unknown}):VolRiskFactorResult[]{
 if(report.monteCarlo||report.joint||report.parametric||report.historical)throw Error('This report is not an independent sensitivity report. Open its complete scenario, Greek or statistical report.');
 if(report.volatilityFactors===undefined)return [];
 if(!Array.isArray(report.volatilityFactors))throw Error('The report states volatility factors in an unsupported shape.');
 return report.volatilityFactors;
}
export function riskWorkDetails(report:RiskWorkReport){
  return [
    `Materialization · ${report.work.rebuiltCurveNodes} curve nodes evaluated · ${report.work.reusedCurveNodes} reused.`,
    ...report.connectedScenarios.map((m,i)=>`Connected market ${i+1} · ${m.work.evaluatedNodes} graph nodes evaluated · ${m.work.reusedReads} reused reads · ${m.work.affectedNodes} affected nodes · ${m.work.traversedAffectedEdges} affected edges traversed · ${m.preparation.sourceCompilations} source compilations · ${m.preparation.declaredSourceNodes} declared source nodes.`),
  ];
}
