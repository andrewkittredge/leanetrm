import {displayExactInstant} from './market-view.js';
import {displayPaymentDate} from './payment-date.js';
export type LngCashRow=Record<string,unknown>;
type Balance={determinationId:string;documentId:string|null;amount:string;paid:string;applied:string;open:string;dueAt:string};
export type LngCashRead={context:Record<string,unknown>;at:string;historical:boolean;display:{quantityUnit:string;currency:string};
 state:{version:number;canWrite:boolean;head:LngCashRow;contract:LngCashRow;components:{slot:number;role:string;stage:string;basis:string;amount:string;direction:number;dueAt:string}[];
 certificates:LngCashRow[];determinations:LngCashRow[];documents:LngCashRow[];cashPayments:LngCashRow[];creditApplications:LngCashRow[]};
 quantityOptions:{code:string;unit_code:string;basis_code:string;dimension_code:string;symbol:string;conversion_code:string|null;energy_per_mass:string|null}[];
 physical:{forecastEnergy:string;loadEnergy:string|null;dischargeEnergy:string|null};
 cash:{determined:string;paid:string;payable:string;receivable:string;unissuedPayable:string;unissuedReceivable:string;
 components:{slot:number;determined:string;paid:string;payable:string;receivable:string;balances:Balance[]}[]}};
const node=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;return n;};

// Values are already calculated by the authorized backend. This view preserves
// gross obligations and the separate custody histories without netting in TS.
export function renderLngCashSummary(host:HTMLElement,detail:LngCashRead,zone:string,mode:'delivery'|'cash'){
 const expanded=new Set([...host.querySelectorAll<HTMLDetailsElement>('details[open]')].map(d=>d.dataset.section));host.replaceChildren();host.className='indexed-crude-summary';
 const {state:s,physical:p,cash,display}=detail;
 const label=(id:unknown,rows:LngCashRow[])=>String(rows.find(r=>r.id===id)?.business_key??id);
 const role=(slot:unknown)=>s.components.find(c=>c.slot===slot)?.role??String(slot);
 const instant=(value:unknown)=>displayExactInstant(String(value),zone);
 function facts(title:string,values:[string,string][]){const section=node('section'),dl=node('dl');section.className='card';dl.className='lifecycle-review-facts';section.append(node('h4',title),dl);for(const [name,value] of values)dl.append(node('dt',name),node('dd',value));return section;}
 function history(key:string,title:string){const section=node('details');section.className='card';section.dataset.section=key;section.open=expanded.has(key);section.append(node('summary',title));host.append(section);return section;}
 function table(parent:HTMLElement,title:string,headers:string[],rows:string[][]){
  parent.append(node('h4',title));if(!rows.length){parent.append(node('p','No records in this operating context.'));return;}
  const wrap=node('div'),table=node('table');wrap.className='indexed-crude-table';wrap.tabIndex=0;wrap.setAttribute('role','region');wrap.setAttribute('aria-label',title);table.setAttribute('aria-label',title);
  const head=table.createTHead().insertRow();for(const value of headers){const th=node('th',value);th.scope='col';head.append(th);}const body=table.createTBody();for(const values of rows){const row=body.insertRow();for(const value of values)row.insertCell().textContent=value;}wrap.append(table);parent.append(wrap);
 }
 const cards=node('div');cards.className='indexed-crude-cards';host.append(cards);
 cards.append(facts('Cargo energy · '+display.quantityUnit,[['Booked forecast',p.forecastEnergy],['Latest load certificate',p.loadEnergy??'Not recorded'],['Latest discharge certificate',p.dischargeEnergy??'Not recorded']]),
  facts('Cash · '+display.currency,[['Determined',cash.determined],['External cash',cash.paid],['Issued payable',cash.payable],['Issued receivable',cash.receivable],['Unissued payable',cash.unissuedPayable],['Unissued receivable',cash.unissuedReceivable]]),
  facts('Independent contractual clauses',[['Billable stage',String(s.contract.billable_stage)],['Title clause',String(s.contract.title_clause)],['Risk clause',String(s.contract.risk_clause)]]));
 host.append(node('p','Certificates retain measurements and quality independently. Only conforming certificates can determine cash in this profile. Negative cash is payable or paid; positive cash is receivable or received.'));
 const certificates=history('certificates','Load and discharge certificate history · '+s.certificates.length);certificates.open=mode==='delivery'||expanded.has('certificates');
 table(certificates,'Custody certificates',['Reference / revision','Stage','Original quantity / basis','Gross energy · '+display.quantityUnit,'Quality','Completed','Quality evidence'],s.certificates.map(r=>[`${r.business_key} · ${r.revision}`,String(r.stage),`${r.original_quantity} · ${r.quantity_code}${r.conversion_code?' · '+r.conversion_code:''}`,String(r.gross_energy),String(r.quality),instant(r.completed_at),String(r.quality_evidence)]));
 const obligations=history('obligations','Component obligations and issued documents');obligations.open=mode==='cash'||expanded.has('obligations');
 table(obligations,'Independent cash terms',['Component','Certificate','Basis','Rate / amount','Direction','Initial due'],s.components.map(c=>[c.role,c.stage,c.basis,c.amount,c.direction===-1?'Pay':'Receive',displayPaymentDate(c.dueAt)]));
 table(obligations,'Gross obligations · '+display.currency,['Component','Determination','Document','Contribution','Paid','Applied credit','Open','Due'],cash.components.flatMap(c=>c.balances.map(b=>[role(c.slot),label(b.determinationId,s.determinations),b.documentId?label(b.documentId,s.documents):'Unissued',b.amount,b.paid,b.applied,b.open,displayPaymentDate(b.dueAt)])));
 const determinations=history('determinations','Certificate-linked cash determinations · '+s.determinations.length);
 table(determinations,'Determination evidence',['Reference','Component','Certificate','Full entitlement','Contribution','Effective','Evidence'],s.determinations.map(d=>[String(d.business_key),role(d.slot),label(d.certificate_id,s.certificates),String(d.rounded_total),String(d.contribution),instant(d.effective_at),String(d.evidence)]));
 table(obligations,'Issued documents',['Reference','Component','Determinations','Adjusts','Effective','Evidence'],s.documents.map(d=>[String(d.business_key),role(d.slot),(d.determinations as string[]).map(id=>label(id,s.determinations)).join(', '),(d.adjusts as string[]).map(id=>label(id,s.documents)).join(', ')||'—',instant(d.effective_at),String(d.evidence)]));
 const payments=history('payments','External cash and credit applications');
 table(payments,'External payments · '+display.currency,['Reference','Component','Allocations','Amount','Effective','Evidence'],s.cashPayments.map(r=>[String(r.business_key),role(r.slot),(r.allocations as LngCashRow[]).map(a=>`${label(a.determinationId,s.determinations)}: ${a.amount}`).join('; '),String(r.amount),instant(r.effective_at),String(r.evidence)]));
 table(payments,'Applied credits · '+display.currency,['Reference','Component','Payable','Receivable','Amount','Evidence'],s.creditApplications.map(r=>[String(r.business_key),role(r.slot),label(r.payable_id,s.determinations),label(r.receivable_id,s.determinations),String(r.amount),String(r.evidence)]));
}
