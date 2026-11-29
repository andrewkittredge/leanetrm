import {cloneRead} from './read-references.js';
import {displayPaymentDate} from './payment-date.js';
import type {Catalog} from './ppa-contract.js';
import {displayInstant,timeLabels} from './market-view.js';
import {amountText} from './amount-display.js';
import {PendingCommand,type RequestCommand} from './pending-command.js';
export type Exact={numerator:string;denominator:string};
export const exactText=(value:Exact|null|undefined):string=>value==null?'Unavailable':value.denominator==='1'?value.numerator:`${value.numerator}/${value.denominator}`;
// An exact amount at the display precision once the read's amounts are prepared; its exact fraction until then.
export const shownExact=(value:Exact|null|undefined,kind:'money'|'price'|'quantity')=>value==null?'Unavailable':amountText(exactText(value),kind);
export type Measures={valueExcludingOverdue:Exact;completePv:Exact|null;unavailableReason:string|null;overdueKnownBalance:Exact;overdueEstimated:Exact;classes?:{kind:string;amount:Exact}[];coverages?:{kind:string;amount:Exact}[]};
export function measureRows(m:Measures):string[][]{return [
 ['Complete PV',m.completePv===null?`Unavailable · ${m.unavailableReason}`:shownExact(m.completePv,'money')],
 ['Value excl. overdue cash (undue PV + holdings)',shownExact(m.valueExcludingOverdue,'money')],
 ['Overdue balance (known)',shownExact(m.overdueKnownBalance,'money')],['Overdue (estimated)',shownExact(m.overdueEstimated,'money')]];}
/** The words a label gives its field: its own text and that of its other children, never the choices or value of the control inside it. */
type LabelNode={nodeName:string;textContent:string|null;childNodes?:ArrayLike<LabelNode>};
const controls=new Set(['INPUT','SELECT','TEXTAREA']);
export function labelText(label:LabelNode):string{
  return Array.from(label.childNodes??[]).filter(child=>!controls.has(child.nodeName)).map(child=>child.textContent??'').join('').trim();
}
export type Reference={revision?:{catalogId:string;revisionId:string};code:string};
export function quantityLabel(reference:Reference,catalog:Pick<Catalog,'reference'|'references'>):string{
 if(reference.revision?.catalogId!==catalog.reference.catalogId||reference.revision?.revisionId!==catalog.reference.revisionId)throw Error('The displayed quantity requires a different exact reference revision.');
 const spec=catalog.references.quantitySpecs.find(s=>s.code===reference.code),unit=catalog.references.units.find(u=>u.code===spec?.unit_code);
 if(!spec||!unit||!unit.symbol)throw Error('The exact quantity unit is unavailable in this catalog.');
 return String(unit.symbol);
}
export type InspectionRow={interval:{start:string;end:string};quantity:Exact;quantitySpecification?:Reference;currency?:{code:string};amount:Exact;presentValue?:Exact|null;kind:string;quantityState:string;economicClass:string;coverage:string;valueAt:string;priceComponents?:{price:Exact&{unit?:{currency:{code:string};quantity:Reference;multiplier:string}};state:string}[]};
export function scheduleValueDate(row:{kind:string;valueAt:string},zone:string){return row.kind==='Payment'?displayPaymentDate(row.valueAt):displayInstant(row.valueAt,zone);}
export function inspectionRows(rows:InspectionRow[],zone:string,label:(reference:Reference)=>string=r=>r.code):string[][]{
 const labels=timeLabels(rows.flatMap(r=>[r.interval.start,r.interval.end]),zone);
 const unitOf=(u:{currency:{code:string};quantity:Reference;multiplier:string})=>`${u.multiplier==='1'?'':u.multiplier+' '}${u.currency.code.toUpperCase()} / ${label(u.quantity)}`;
 return rows.map((r,i)=>[labels[i*2],labels[i*2+1],r.kind,shownExact(r.quantity,'quantity')+(r.quantitySpecification?' '+label(r.quantitySpecification):''),r.quantityState,(r.priceComponents??[]).map(p=>`${shownExact(p.price,'price')}${p.price.unit?' '+unitOf(p.price.unit):''} · ${p.state}`).join('; '),shownExact(r.amount,'money')+(r.currency?' '+r.currency.code.toUpperCase():''),shownExact(r.presentValue,'money')+(r.currency?' '+r.currency.code.toUpperCase():''),r.economicClass,r.coverage,scheduleValueDate(r,zone)]);
}
type Binding={tradeId:string;bindingId:string;definitionRevisionId:string;referenceCatalogId:string;referenceRevisionId:string;reasons:string[]};
export type RefusalParts={message:string;code:string;facts:[string,string][];bindings:string[][]};
const isRecord=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const texts=(value:unknown)=>Array.isArray(value)&&value.every(v=>typeof v==='string');
/** A refusal's message, its labelled details and one row per affected binding. A detail of a shape this screen does not know is shown exactly as sent. */
export function refusalParts(error:{code?:string;message?:string;scope?:unknown;selectedBundle?:unknown;affectedBindings?:unknown}):RefusalParts{
 const facts:[string,string][]=[];
 if(error.scope!==undefined){const s=error.scope;facts.push(['Requested scope',isRecord(s)&&typeof s.scope==='string'&&texts(s.selectedIds)?`${s.scope}: ${(s.selectedIds as string[]).join(', ')}`:JSON.stringify(s)]);}
 const b=error.selectedBundle;
 if(isRecord(b)&&['definitionRevisionId','referenceCatalogId','referenceRevisionId'].every(k=>typeof b[k]==='string'))
  facts.push(['Selected definition revision',b.definitionRevisionId as string],['Selected reference catalog',b.referenceCatalogId as string],['Selected reference revision',b.referenceRevisionId as string]);
 else if(b!==undefined)facts.push(['Selected revisions',JSON.stringify(b)]);
 const affected=error.affectedBindings,known=Array.isArray(affected)&&affected.every(a=>isRecord(a)&&['tradeId','bindingId','definitionRevisionId','referenceCatalogId','referenceRevisionId'].every(k=>typeof a[k]==='string')&&texts(a.reasons));
 if(affected!==undefined&&!known)facts.push(['Affected bindings',JSON.stringify(affected)]);
 return {message:error.message??'',code:error.code??'',facts,
  bindings:known?(affected as Binding[]).map(a=>[a.tradeId,a.bindingId,a.definitionRevisionId,a.referenceCatalogId,a.referenceRevisionId,a.reasons.join(', ')]):[]};
}
// A reviewed body is copied once. An uncertain write cannot be changed or silently replaced.
type CommandStorage=Pick<Storage,'getItem'|'setItem'|'removeItem'>;
export class ReviewedPpaCommand{
 private readonly pending=new PendingCommand(code=>!!code&&(code.startsWith('ppa_')||['access_denied','request_too_large','trade_party'].includes(code)));
 constructor(private readonly storage?:CommandStorage,private readonly key=''){
  try{const saved=JSON.parse(storage?.getItem(key)??'null');if(saved&&['ppa/book','ppa/amend','ppa/terminate'].includes(saved.path)&&typeof saved.operationId==='string'&&saved.body&&typeof saved.body==='object'&&!Array.isArray(saved.body))this.pending.command={...saved,uncertain:true};}catch{/* Browser drafts never grant authority. */}
 }
 private retain(){try{if(this.command)this.storage?.setItem(this.key,JSON.stringify(this.command));else this.storage?.removeItem(this.key);}catch{/* The exact request remains available in memory for this visit. */}}
 get command():RequestCommand|undefined{return this.pending.command;}
 review(path:string,body:Record<string,unknown>,id?:()=>string){return this.pending.begin(path,body,id);}
 invalidate(){if(!this.command?.uncertain)this.pending.clear();this.retain();}
 sending(){const prior=this.pending.sending();this.retain();return prior;}
 failed(code:string|undefined,prior:boolean){this.pending.failed(code,prior);this.retain();}
 complete(){this.pending.clear();this.retain();}
}

// Editing a shared form never silently replaces a retained side's independent source.
export function componentQuantity<T>(selected:T,retained:T|undefined,choice:string):T{
 if(choice==='selected')return cloneRead(selected);
 if(choice==='retained'&&retained!==undefined)return cloneRead(retained);
 throw Error('Choose the retained component quantity or the explicitly selected delivery quantity.');
}
