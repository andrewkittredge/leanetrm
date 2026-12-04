import {cloneRead} from './read-references.js';
/** Presentation transport only. Targets, units and containment policies are
 * offered by the backend; membership resolution and shock arithmetic stay there. */
// D502: the default shock a target's curves give it, as the catalog states it; only a configured one carries a size.
export type ShockDefaultOffer={status:'configured'|'missing'|'conflict'|'invalid';size:string|null;reason:string|null;sources:unknown[]};
export type ScenarioTarget={id:string;label:string;coordinate:string;kind:string;unit:string;priceUnit:unknown;factor:{coordinate:string;target:Record<string,unknown>};
  shockDefault?:ShockDefaultOffer};
export type ScenarioShift={factor:ScenarioTarget['factor'];size:string;convention:string};
export type VolSurfaceDynamics='sticky_strike_v1'|'sticky_moneyness_model_v1';
export type VolDynamicsChoice={id:VolSurfaceDynamics;label:string};
export type VolSurfaceShockDefaultOffer={id:string;revision:number;basis:'absolute'|'relative';amount:string};
export type VolSurfaceShockTarget={
 id:string;label:string;
 target:{definitionRevisionId:string;product:{referenceCatalogId:string;referenceRevisionId:string;code:string}};
 surfaceRevisionId:string;bindingId:string;bindingRevision:number;productCode:string;productName:string;
 definitionId:string;definitionVersion:number;definitionCode:string;definitionName:string;
 transportWingRule?:string|null;
 model:string;solverPolicy:string;activeSeriesCount:number;
 shockDefault:VolSurfaceShockDefaultOffer|null;
};
export type VolSurfaceBump={target:VolSurfaceShockTarget['target'];basis:'absolute'|'relative';size:string;convention:string};
export type VolSurfaceShift={target:VolSurfaceShockTarget['target'];size:string;convention:string};
export function scenarioShift(target:ScenarioTarget|undefined,size:string,convention:string,bucket?:{from:string;to:string}):ScenarioShift{
 if(!target)throw Error('Choose an available scenario target.');
 const factor=cloneRead(target.factor);
 if(target.kind==='delivery_bucket'){
  if(!bucket?.from||!bucket.to)throw Error('Enter the delivery start and exclusive end for this bucket.');
  factor.target={...factor.target,from:bucket.from,to:bucket.to};
 }
 return {factor,size,convention};
}
export function volSurfaceBump(
 target:VolSurfaceShockTarget|undefined,
 basis:string,
 size:string,
 conventions:{absolute:string;relative:string}|undefined,
):VolSurfaceBump{
 if(!target)throw Error('Choose an available bound volatility surface.');
 if(basis!=='absolute'&&basis!=='relative')throw Error('Choose the volatility shock basis (absolute vol points or relative % of vol).');
 const trimmed=size.trim();
 if(!trimmed)throw Error(basis==='relative'?'Enter a positive relative volatility bump (for example 0.05 for 5% of vol).':'Enter a positive absolute volatility bump (for example 0.01 for 1 vol pt).');
 const convention=conventions?.[basis];
 if(!convention)throw Error('The risk catalog did not offer a volatility bump convention for this basis.');
 return {target:cloneRead(target.target),basis,size:trimmed,convention};
}
export function volSurfaceShift(
 target:VolSurfaceShockTarget|undefined,
 basis:string,
 size:string,
 conventions:{absolute:string;relative:string}|undefined,
):VolSurfaceShift{
 if(!target)throw Error('Choose an available bound volatility surface.');
 if(basis!=='absolute'&&basis!=='relative')throw Error('Choose the volatility stress convention (absolute vol points or relative % of vol).');
 const trimmed=size.trim();
 if(!trimmed)throw Error(basis==='relative'?'Enter a signed relative volatility shift above -1 (for example 0.05 or -0.05).':'Enter a signed absolute volatility shift (for example 0.02 or -0.02).');
 const convention=conventions?.[basis];
 if(!convention)throw Error('The risk catalog did not offer a volatility stress convention for this basis.');
 return {target:cloneRead(target.target),size:trimmed,convention};
}

const rejectedRiskAdmissions=new Set(['risk_hybrid_policy','risk_pca_hybrid_qualification','risk_pca_hybrid_policy','risk_pca_hybrid_numeric','risk_monte_carlo_policy','risk_monte_carlo_scope','risk_monte_carlo_history','risk_monte_carlo_capacity','risk_monte_carlo_covariance','risk_monte_carlo_numeric','risk_monte_carlo_exposures','risk_monte_carlo_input','risk_parametric_numeric','risk_result_limit','risk_historical_input','risk_statistical_history','risk_historical_scope','risk_historical_policy','risk_historical_samples','risk_historical_exposures','risk_historical_comparison','risk_historical_capacity','request_format','request_too_large','request_token','access_denied','risk_context','risk_job_context','risk_job_conflict','risk_factor','risk_bump','risk_stress','scenario_shift','scenario_coordinate','scenario_target','scenario_bucket','scenario_volatility','vol_surface_shock_policy','vol_dynamics','vol_dynamics_policy','vol_dynamics_wing_rule_missing','vol_dynamics_unfitted','vol_dynamics_wing_refused','vol_dynamics_nonpositive','unit_mismatch','risk_position','risk_convention','risk_policy','risk_detail','numeric_format','numeric_range','futures_context','portfolio_context','portfolio_policy','swap_risk_model','blotter_view','risk_joint_contract','risk_joint_input','risk_scenario_capacity','risk_size','risk_sensitivity','risk_axis_input','risk_job_run','risk_parametric_policy','risk_parametric_scope','risk_parametric_delta','risk_parametric_capacity','risk_parametric_input','risk_history_capture','risk_capture_capacity','risk_history_manifest','risk_history_policy','risk_history_calendar','risk_history_clock','risk_history_capacity','risk_history_window']);
export function knownRiskRejection(code:string|undefined):boolean{return !!code&&rejectedRiskAdmissions.has(code);}
