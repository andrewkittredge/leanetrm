// A refusal the page has no wording of its own for, in the server's words.
import {friendly} from './market-view.js';
type AffectedBinding={tradeId?:unknown;tradeReference?:unknown;reason?:unknown;reasons?:unknown};
type Refusal={code?:unknown;message?:unknown;affectedBindings?:unknown};

const generic='The app could not complete that request. Please refresh and try again.';
// Each reason as the end of a sentence that starts with the number of trades.
const reasons:Record<string,[one:string,many:string]>={
 exact_bundle_whole_operation_v1:['was booked under other reference or definition versions than the selected market data','were booked under other reference or definition versions than the selected market data'],
 missing_curve_view:['needs a curve the selected market data omits','need a curve the selected market data omits'],
 ppa_definition_revision:['uses a market-data version different from the selected prices','use a market-data version different from the selected prices'],
 ppa_reference_revision:['uses a reference-data version different from the selected inputs','use a reference-data version different from the selected inputs'],
 ppa_terms:['has PPA terms incompatible with the selected inputs','have PPA terms incompatible with the selected inputs'],
};

function affected(bindings:unknown):string[]{
 if(!Array.isArray(bindings))return [];
 const byReason=new Map<string,Set<string>>();
 for(const b of bindings as AffectedBinding[]){
  if(typeof b?.tradeId!=='string')continue;
  const codes=new Set([...(typeof b.reason==='string'?[b.reason]:[]),...(Array.isArray(b.reasons)?b.reasons.filter((r):r is string=>typeof r==='string'):[])]);
  for(const reason of codes)byReason.set(reason,(byReason.get(reason)??new Set()).add(b.tradeId));
 }
 return [...byReason].map(([reason,trades])=>{
  const [one,many]=reasons[reason]??[`could not be included (${friendly(reason)})`,`could not be included (${friendly(reason)})`];
  // An older response may lack a readable trade reference. Keep its exact ID
  // available so the refusal never hides which positions need attention.
  const names=[...new Set((bindings as AffectedBinding[]).filter(b=>typeof b?.tradeId==='string'&&trades.has(b.tradeId)).map(b=>typeof b.tradeReference==='string'&&b.tradeReference.trim()?b.tradeReference:String(b.tradeId)))];
  return `${trades.size} ${trades.size===1?'trade '+one:'trades '+many}${names.length?': '+names.join(', '):''}.`;
 });
}

export function requestRefusal(error:Refusal):string{
 // A request the server could not read means the page and the server disagree, which a refresh resolves.
 const message=error.code==='ppa_definition_revision'||error.code==='ppa_reference_revision'
  ?'The selected market data does not match every trade.'
  :error.code!=='request_format'&&typeof error.message==='string'&&error.message.trim()?error.message.trim():generic;
 const trades=affected(error.affectedBindings);
 return trades.length?[message,...trades,'Review the affected positions in the Blotter before choosing a different scope.'].join('\n'):message;
}
