// Pure DOM-free presentation helpers and types for D512 volatility surface definitions and absolute default shocks.
import {friendly,publicText,referenceName} from './market-view.js';

export type VolSurfaceProductRef={referenceCatalogId:string;referenceRevisionId:string;code:string;name?:string;exerciseStyle?:string};
export type VolSurfaceShockBasis='absolute'|'relative';
export type VolTransportWingRule='model_continuation_v1'|'refuse';
export type VolSurfaceShockDefault={basis:VolSurfaceShockBasis;amount:string};
export type VolSurfaceShockOwner={catalogId:string;definitionId:string;version:number};
export type VolSurfaceShockDefaultRevision={id:string;owner?:VolSurfaceShockOwner;revision:number;previousId?:string|null;default:VolSurfaceShockDefault;effectiveAt:string|null;knownAt:string;reason:string};
export type VolSurfaceShockDefaultState={stated?:VolSurfaceShockOwner;owner?:VolSurfaceShockOwner;status:'configured'|'missing';selected:VolSurfaceShockDefaultRevision|null;headRevision:number};
export type VolSurfaceDefinitionVersion={
 id:string;version:number;generation:number;state:'draft'|'published';code:string;name:string;
 product:VolSurfaceProductRef;model:string;solverPolicy:string;
 transportWingRule?:VolTransportWingRule|null;
 publicationOrder:number|null;publishedAt:string|null;knownFrom:string|null;
 activeShockDefault?:VolSurfaceShockDefaultRevision|null;
};
export type VolSurfaceDefinitionSelection={id:string;version:number};
export type VolSurfaceBindingDefinitionSummary={id:string;version:number;code:string;name:string;model:string;solverPolicy:string;transportWingRule?:VolTransportWingRule|null};
export type VolSurfaceBindingRevision={
 id:string;product:VolSurfaceProductRef;revision:number;previousId?:string|null;
 definition:VolSurfaceBindingDefinitionSummary;effectiveAt:string|null;knownAt:string;reason:string;
};
export type VolSurfaceBindingState={
 stated?:VolSurfaceProductRef;product?:VolSurfaceProductRef;status:'bound'|'unbound';
 selected:VolSurfaceBindingRevision|null;headRevision:number;
};

const MODEL_LABELS:Record<string,string>={
 smile_quadratic_log_moneyness_v1:'Quadratic log-moneyness smile · version 1',
};
const SOLVER_LABELS:Record<string,string>={
 american_futures_option_crr_v1:'Cox–Ross–Rubinstein binomial tree (American)',
 european_futures_option_black76_v1:'Black-76 formula (European)',
};
const WING_RULE_LABELS:Record<string,string>={
 model_continuation_v1:'Model continuation (v1)',
 refuse:'Refuse outside fitted strikes',
};

export function volModelLabel(modelId:string):string{
 if(!Object.hasOwn(MODEL_LABELS,modelId))throw Error(`Unsupported volatility model '${modelId}'.`);
 return MODEL_LABELS[modelId];
}

export function solverPolicyLabel(policyId:string):string{
 if(!Object.hasOwn(SOLVER_LABELS,policyId))throw Error(`Unsupported option solver policy '${policyId}'.`);
 return SOLVER_LABELS[policyId];
}

export function transportWingRuleLabel(rule:string|null|undefined):string{
 if(rule==null||rule==='')return 'None (sticky strike only)';
 if(!Object.hasOwn(WING_RULE_LABELS,rule))throw Error(`Unsupported transport wing rule '${rule}'.`);
 return WING_RULE_LABELS[rule];
}

// Exact decimal string shift by 2 places (annualized fraction -> vol points or percent), half-to-even rounding. Display only.
function exactVolPoints(value:string):string{
 const match=/^(-?)(\d+)(?:\.(\d+))?$/.exec(value.trim());
 if(!match)throw Error('Expected exact decimal text for volatility shock amount.');
 const [,minus,whole,fraction='']=match,places=2,kept=2+places,digits=fraction.padEnd(kept,'0'),rest=digits.slice(kept);
 let scaled=BigInt(whole+digits.slice(0,kept));
 if(rest[0]>'5'||rest[0]==='5'&&(/[1-9]/.test(rest.slice(1))||scaled%2n===1n))scaled++;
 const text=scaled.toString().padStart(places+1,'0');
 return (scaled===0n?'':minus?'-':'')+text.slice(0,-places)+'.'+text.slice(-places);
}

/** Formats an absolute or relative volatility default shock cleanly without floating-point arithmetic. */
export function volShockDefaultText(value:VolSurfaceShockDefault):string{
 if(value.basis==='absolute')return `±${value.amount} (±${exactVolPoints(value.amount)} vol pts)`;
 if(value.basis==='relative')return `±${value.amount} (±${exactVolPoints(value.amount)}% relative)`;
 throw Error('Unsupported volatility shock basis.');
}

/** Parses user input for an explicit absolute or relative volatility default shock without supplying any silent default. */
export function volShockDefaultInput(amount:string,basis:string):VolSurfaceShockDefault{
 const normalizedBasis=(basis??'').trim();
 if(normalizedBasis!=='absolute'&&normalizedBasis!=='relative')
  throw Error('Choose the default volatility shock basis (absolute vol points or relative % of vol).');
 const trimmed=amount.trim();
 if(!trimmed)throw Error(normalizedBasis==='relative'
  ?'Enter the default relative volatility shock amount (for example 0.05 for 5% of volatility).'
  :'Enter the default volatility shock amount (for example 0.01 for one volatility point).');
 return {basis:normalizedBasis,amount:trimmed};
}

export function surfaceDefinitionKey(id:string,version:number):string{return `${id}|${version}`;}

export function volSurfaceProductKey(product:Pick<VolSurfaceProductRef,'referenceCatalogId'|'referenceRevisionId'|'code'>):string{
 return `${product.referenceCatalogId}|${product.referenceRevisionId}|${product.code}`;
}

export function parseSurfaceDefinitionValue(value:string):VolSurfaceDefinitionSelection|null{
 const trimmed=value.trim();
 if(!trimmed)return null;
 const parts=trimmed.split('|');
 if(parts.length!==2||!parts[0]||!/^[1-9]\d*$/.test(parts[1]))return null;
 return {id:parts[0],version:Number(parts[1])};
}

/** Clean human choice label for selecting a published definition on Vol surfaces. */
export function volSurfaceDefinitionChoiceLabel(def:VolSurfaceDefinitionVersion):string{
 const base=`${referenceName(def.name,def.code)} · v${def.version}`;
 if(!def.activeShockDefault)return `${base} · No active default shock`;
 return `${base} · ${volShockDefaultText(def.activeShockDefault.default)}`;
}

/** Formats definitions and their resolved shock states into shared DataGrid rows without raw implementation ids. */
export function volSurfaceDefinitionRows(
 definitions:readonly VolSurfaceDefinitionVersion[],
 statesByKey:ReadonlyMap<string,Pick<VolSurfaceShockDefaultState,'status'|'selected'|'headRevision'>>
):string[][]{
 return definitions.map(def=>{
  const state=statesByKey.get(surfaceDefinitionKey(def.id,def.version));
  const shock=def.state==='draft'?'Assigned on publish'
   :state?.selected?`${volShockDefaultText(state.selected.default)} · rev ${state.selected.revision}`
   :state?.headRevision?'Takes effect later':'Not configured';
  return [
   publicText(def.name),
   publicText(def.code),
   publicText(referenceName(def.product.name??def.product.code,def.product.code)),
   volModelLabel(def.model),
   solverPolicyLabel(def.solverPolicy),
   transportWingRuleLabel(def.transportWingRule),
   friendly(def.state),
   String(def.version),
   shock,
  ];
 });
}

/** Formats listed option products and their active certified surface bindings into shared DataGrid rows. */
export function volSurfaceBindingRows(
 products:readonly VolSurfaceProductRef[],
 statesByProductKey:ReadonlyMap<string,Pick<VolSurfaceBindingState,'status'|'selected'|'headRevision'>>,
 formatInstant:(iso:string)=>string,
 bindingSetupLoaded=true
):string[][]{
 return products.map(product=>{
  const state=statesByProductKey.get(volSurfaceProductKey(product));
  const selected=state?.selected;
  const status=!bindingSetupLoaded?'No close selected':selected?'Bound':state?.headRevision?'Takes effect later':'Unbound';
  const target=selected?`${referenceName(selected.definition.name,selected.definition.code)} · v${selected.definition.version}`:'—';
  const revision=selected?String(selected.revision):state?.headRevision?String(state.headRevision):'—';
  const effective=selected?(selected.effectiveAt?formatInstant(selected.effectiveAt):'From the product\'s start'):'—';
  return [
   publicText(referenceName(product.name??product.code,product.code)),
   publicText(product.code),
   product.exerciseStyle?friendly(product.exerciseStyle):'—',
   status,
   publicText(target),
   revision,
   effective,
  ];
 });
}
