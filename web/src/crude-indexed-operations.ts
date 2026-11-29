import {cloneRead} from './read-references.js';
import {displayExactInstant} from './market-view.js';
import {displayPaymentDate,paymentDateInput} from './payment-date.js';
import {zonedInput} from './user-time.js';
import type {RequestCommand} from './pending-command.js';
type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type Row=Record<string,unknown>;
type Balance={determinationId:string;documentId:string|null;amount:string;paid:string;applied:string;open:string;dueAt:string};
type Read={context:Record<string,unknown>;at:string;historical:boolean;state:{version:number;canWrite:boolean;head:Row;assessment:Row;receipts:Row[];determinations:Row[];documents:Row[];invoices:Row[];cashPayments:Row[];creditApplications:Row[]};physical:{accepted:string;remaining:string;owned:string};cash:{currency:string;payable:string;receivable:string;paid:string;unissuedPayable:string;unissuedReceivable:string;balances:Balance[]};fee:null|{invoiced:string;paid:string;uninvoiced:string;invoices:{invoiceId:string;amount:string;paid:string;open:string;dueAt:string}[]}};
const kinds=[['receipt','Accept receipt into owned inventory'],['determination','Determine provisional or final cash'],['document','Issue invoice or adjustment document'],['payment','Record external payment or refund'],['credit_application','Apply reviewed credit'],['fee_invoice','Issue fixed handling fee'],['fee_payment','Record fixed fee payment']] as const;

export function setupCrudeIndexedOperations(o:{api:Api;act:(f:()=>Promise<void>)=>Promise<void>;busy:()=>boolean;actor:()=>string;zone:()=>string;
 context:()=>Record<string,unknown>;retained:()=>Record<string,unknown>|undefined;host:()=>HTMLElement;queue:(c:RequestCommand)=>Promise<void>;pending:()=>RequestCommand|undefined;changed:()=>void}){
 const root=document.createElement('section');root.id='crude-indexed-operations';root.className='editing';root.hidden=true;document.getElementById('editor-shelf')!.append(root);
 root.innerHTML=`<h3>Indexed receipt cash</h3><p>Receipts transfer title into owned inventory. Price determinations, issued documents, external cash and reviewed credits retain separate histories.</p>
 <form data-read><label>Operating business date<input name="businessDate" type="date" required></label><button type="submit">Read receipts and cash</button></form>
 <p data-message role="status"></p><div data-ledger></div><form data-command hidden><div class="schedule-fields">
 <label>Operation<select name="kind"><option value="">Choose operation</option></select></label><label>Business reference<input name="businessKey" required></label>
 <label>Effective time · <span data-zone></span><input name="effectiveAt" type="datetime-local" step="1" required></label><label>Evidence<input name="evidence" required maxlength="500"></label>
 <label data-for="receipt">Certified received volume<input name="quantity" inputmode="decimal"></label>
 <label data-for="receipt"><input name="title" type="checkbox">Title transferred to the booked legal entity at the booked custody point</label>
 <label data-for="determination fee_invoice">Accepted receipt<select name="receipt"></select></label>
 <label data-for="determination">Price stage<select name="stage"><option value="">Choose stage</option><option value="provisional">Provisional</option><option value="final">Final or correction</option></select></label>
 <label data-for="determination">Due date<input name="dueAt" type="date"></label>
 <p data-for="determination" class="field-help">Use the booked due date for ordinary provisional/final cash. Enter the reviewed due date explicitly for a correction, credit or late final determination.</p>
 <label data-for="document">Determinations to issue<select name="determinations" multiple></select></label>
 <label data-for="document">Documents being adjusted<select name="adjusts" multiple></select></label>
 <label data-for="payment">Issued obligation<select name="obligation"></select></label>
 <label data-for="credit_application">Payable obligation<select name="payable"></select></label><label data-for="credit_application">Receivable obligation<select name="receivable"></select></label>
 <label data-for="fee_payment">Fee invoice<select name="feeInvoice"></select></label>
 <label data-for="payment credit_application fee_payment">Cash amount<input name="amount" inputmode="decimal"></label>
 <p data-for="payment fee_payment" class="field-help">Enter a negative amount for cash paid, a positive amount for cash received.</p>
 <p data-for="credit_application" class="field-help">Enter a positive amount to apply. This allocates credit and does not record a bank payment.</p>
 </div><button type="submit">Review operation</button><button type="button" data-record disabled>Record reviewed operation</button></form><dl data-preview></dl>`;
 const get=<T extends HTMLElement>(s:string)=>root.querySelector<T>(s)!;
 const field=(n:string)=>get<HTMLInputElement|HTMLSelectElement>(`[name="${n}"]`);
 const time=zonedInput(field('effectiveAt') as HTMLInputElement,o.zone,o.api),due=paymentDateInput(field('dueAt') as HTMLInputElement);
 const dates=new Map<string,string>();let trade='',generation=0,dirty=false,detail:Read|undefined,reviewed:Record<string,unknown>|undefined,readScope='',displayZone=o.zone();
 const key=()=>o.actor()+':'+trade;
 const scope=()=>{try{return JSON.stringify([key(),o.context(),o.retained()]);}catch{return '';}};
 const historical=()=>{try{return o.context().knowledgeMode==='retained';}catch{return true;}};
 function invalidate(){generation++;dirty=true;reviewed=undefined;get('[data-preview]').replaceChildren();o.changed();sync();}
 function context(){const header=o.context();if(header.knowledgeMode==='retained'){const retained=o.retained();if(!retained||retained.contextId!==header.contextId)throw Error('Reload the exact selected historical context.');return{effectiveOn:retained.effectiveOn,knowledgeMode:'retained',retained:cloneRead(retained),convention:'facility_business_date_end_utc_v1'};}
  if(!field('businessDate').value)throw Error('Choose the operating business date.');return{effectiveOn:field('businessDate').value,knowledgeMode:'current',retained:null,convention:'facility_business_date_end_utc_v1'};}
 const label=(id:unknown,rows:Row[])=>String(rows.find(r=>r.id===id)?.business_key??id);
 function offer(name:string,rows:[string,string][]){const s=field(name) as HTMLSelectElement;s.replaceChildren(...s.multiple?[]:[new Option('Choose…','')],...rows.map(([v,t])=>new Option(t,v)));}
 function table(title:string,headers:string[],rows:string[][]){const host=get('[data-ledger]'),section=document.createElement('section'),h=document.createElement('h4'),t=document.createElement('table');h.textContent=title;const head=t.createTHead().insertRow();for(const text of headers){const th=document.createElement('th');th.textContent=text;head.append(th);}const b=t.createTBody();for(const row of rows){const tr=b.insertRow();for(const text of row)tr.insertCell().textContent=text;}section.append(h,t);host.append(section);}
 function render(choices=true){if(!detail)return;const {state:s,cash,physical,fee}=detail;get('[data-ledger]').replaceChildren();
  table('Owned inventory',['Measure',String(s.head.quantity_unit)],[['Accepted',physical.accepted],['Contract remaining',physical.remaining],['Owned',physical.owned]]);
  table('Consideration cash · '+cash.currency,['Measure','Signed amount'],[['Issued payable',cash.payable],['Issued receivable',cash.receivable],['External cash',cash.paid],['Unissued payable',cash.unissuedPayable],['Unissued receivable',cash.unissuedReceivable]]);
  table('Booked payment dates',['Stage','Date'],[['Provisional',displayPaymentDate(String(s.assessment.provisional_due_at))],['Final',displayPaymentDate(String(s.assessment.final_due_at))]]);
  table('Accepted receipts',['Reference','Volume','Effective','Evidence'],s.receipts.map(r=>[String(r.business_key),String(r.quantity),displayExactInstant(String(r.effective_at),o.zone()),String(r.evidence)]));
  table('Determinations and gross obligations',['Reference','Stage','Issued document','Contribution','Paid','Applied credit','Open','Due'],cash.balances.map(b=>[label(b.determinationId,s.determinations),s.determinations.find(d=>d.id===b.determinationId)?.stage===1?'Provisional':'Final',b.documentId?label(b.documentId,s.documents):'Unissued',b.amount,b.paid,b.applied,b.open,displayPaymentDate(b.dueAt)]));
  table('Retained price evidence',['Determination','Receipt','Exact unit price','Observation time','Observed price','Observation receipt'],s.determinations.flatMap(d=>{
   const price=d.price as Row,observations=d.observations as Row[];const prefix=[String(d.business_key),label(d.receipt_id,s.receipts),`${price.numerator} / ${price.denominator}`];
   return observations.length?observations.map(v=>[...prefix,displayExactInstant(String(v.observedAt),o.zone()),String(v.value),String(v.observation_id)]):[[...prefix,'Booked provisional price','—','—']];
  }));
  table('External cash history',['Reference','Obligation','Signed amount','Evidence'],s.cashPayments.map(p=>[String(p.business_key),label(p.determination_id,s.determinations),String(p.amount),String(p.evidence)]));
  table('Reviewed credit history',['Reference','Payable','Receivable','Amount','Evidence'],s.creditApplications.map(a=>[String(a.business_key),label(a.payable_id,s.determinations),label(a.receivable_id,s.determinations),String(a.amount),String(a.evidence)]));
  if(fee)table('Separate fixed handling fee',['Invoice','Amount','Paid','Open','Due'],fee.invoices.map(i=>[label(i.invoiceId,s.invoices),i.amount,i.paid,i.open,displayPaymentDate(i.dueAt)]));
  if(!choices)return;
  offer('receipt',s.receipts.filter(r=>!s.receipts.some(x=>x.previous_id===r.id)).map(r=>[String(r.id),`${r.business_key} · ${r.quantity} ${s.head.quantity_unit}`]));
  offer('determinations',cash.balances.filter(b=>!b.documentId).map(b=>[b.determinationId,`${label(b.determinationId,s.determinations)} · ${b.amount} ${cash.currency}`]));
  offer('adjusts',s.documents.map(d=>[String(d.id),String(d.business_key)]));
  const obligations=cash.balances.filter(b=>b.documentId&&b.open!=='0').map(b=>[b.determinationId,`${label(b.determinationId,s.determinations)} · open ${b.open} ${cash.currency}`] as [string,string]);
  for(const name of ['obligation','payable','receivable'])offer(name,obligations);
  offer('feeInvoice',fee?.invoices.filter(i=>i.open!=='0').map(i=>[i.invoiceId,`${label(i.invoiceId,s.invoices)} · open ${i.open} ${cash.currency}`])??[]);
  offer('kind',kinds.filter(([k])=>fee||!k.startsWith('fee_')).map(([v,t])=>[v,t]));
 }
 function sync(){
  if(readScope&&readScope!==scope()){generation++;detail=undefined;reviewed=undefined;readScope='';get('[data-ledger]').replaceChildren();get('[data-preview]').replaceChildren();get('[data-message]').textContent='Read receipts and cash in the selected context again.';}
  if(displayZone!==o.zone()){displayZone=o.zone();time.refresh();generation++;reviewed=undefined;get('[data-preview]').replaceChildren();if(detail)render(false);}
  const locked=o.busy()||!!o.pending();get('[data-zone]').textContent=o.zone();
  for(const f of root.querySelectorAll<HTMLInputElement|HTMLSelectElement>('input,select'))f.disabled=locked;
  field('businessDate').disabled=locked||historical();get('[data-command]').hidden=!detail||detail.historical||!detail.state.canWrite;
  const kind=field('kind').value;for(const section of root.querySelectorAll<HTMLElement>('[data-for]')){const show=section.dataset.for!.split(' ').includes(kind);section.hidden=!show;for(const f of section.querySelectorAll<HTMLInputElement|HTMLSelectElement>('input,select')){f.disabled=locked||!show;f.required=show&&f.name!=='adjusts';}}
  get<HTMLButtonElement>('[data-record]').disabled=locked||!reviewed;get<HTMLButtonElement>('[data-read] button').disabled=locked;
 }
 async function refresh(){sync();const request={context:context(),tradeId:trade},g=++generation,started=scope();readScope=started;reviewed=undefined;detail=undefined;get('[data-ledger]').replaceChildren();get('[data-preview]').replaceChildren();get('[data-message]').textContent='Reading the selected operating context…';sync();
  const result=await o.api<Read>('crude/indexed/read',request);if(g!==generation||started!==scope())return;detail=result;dates.set(key(),String(request.context.effectiveOn));dirty=false;render();get('[data-message]').textContent=result.historical?'Historical knowledge · read only':`Current knowledge · operating date ${request.context.effectiveOn}`;sync();o.changed();}
 get<HTMLFormElement>('[data-read]').onsubmit=e=>{e.preventDefault();void o.act(refresh);};
 field('businessDate').onchange=()=>{detail=undefined;get('[data-ledger]').replaceChildren();invalidate();};
 get('[data-command]').addEventListener('input',invalidate);get('[data-command]').addEventListener('change',invalidate);
 get<HTMLFormElement>('[data-command]').onsubmit=e=>{e.preventDefault();void o.act(async()=>{
  sync();if(!detail||detail.historical)throw Error('Read the current operating date first.');const g=generation,started=scope(),zone=o.zone(),kind=field('kind').value;
  if(kind==='determination'){
   const entered=field('dueAt').value,stage=field('stage').value;
   if(stage==='provisional'||stage==='final'){due.set(String(detail.state.assessment[stage==='provisional'?'provisional_due_at':'final_due_at']));field('dueAt').value=entered;}
  }
  const ids=(name:string)=>[...(field(name) as HTMLSelectElement).selectedOptions].map(x=>x.value);
  const fields:Record<string,unknown>=kind==='receipt'?{quantity:field('quantity').value,titleTransferred:(field('title') as HTMLInputElement).checked}:
   kind==='determination'?{receiptId:field('receipt').value,stage:field('stage').value,dueAt:await due.instant()}:
   kind==='document'?{determinationIds:ids('determinations'),adjusts:ids('adjusts')}:
   kind==='payment'?{determinationId:field('obligation').value,amount:field('amount').value}:
   kind==='credit_application'?{payableId:field('payable').value,receivableId:field('receivable').value,amount:field('amount').value}:
   kind==='fee_invoice'?{receiptId:field('receipt').value}:kind==='fee_payment'?{invoiceId:field('feeInvoice').value,amount:field('amount').value}:{};
  const body={context:context(),tradeId:trade,expectedRevision:detail.state.head.revision,expectedVersion:detail.state.version,operationId:crypto.randomUUID(),
   businessKey:field('businessKey').value,profile:'crude_indexed_receipt_cash_v1',effectiveAt:await time.instant(),evidence:field('evidence').value,...fields};
  if(g!==generation||started!==scope()||zone!==o.zone())return;
  const preview=await o.api<{previewHash:string;calculation:{data:Row;unchanged:boolean}}>('crude/indexed/'+kind+'/preview',body);if(g!==generation||started!==scope()||zone!==o.zone())return;
  reviewed={...body,previewHash:preview.previewHash};const d=preview.calculation.data,host=get('[data-preview]');host.replaceChildren();
  const lines:[string,string][]=[['Review',kinds.find(k=>k[0]===kind)?.[1]??'Operation'],['Reference',body.businessKey],['Evidence',body.evidence],['Currency',detail.cash.currency]];
  for(const [key,name] of [['quantity','Certified volume'],['contribution','Signed contribution'],['roundedTotal','Cumulative consideration'],['amount','Amount']] as const)if(d[key]!==undefined)lines.push([name,String(d[key])]);
  if(kind==='fee_invoice'||kind==='fee_payment'){if(String(d.direction)!=='-1'&&String(d.direction)!=='1')throw Error('The reviewed fee requires an explicit cash direction.');lines.push(['Cash direction',String(d.direction)==='-1'?'Pay':'Receive']);}
  if(d.dueAt)lines.push(['Due date',displayPaymentDate(String(d.dueAt))]);if(preview.calculation.unchanged)lines.push(['Existing fact','This identical business fact is already recorded.']);
  for(const [name,value] of lines){const dt=document.createElement('dt'),dd=document.createElement('dd');dt.textContent=name;dd.textContent=value;host.append(dt,dd);}sync();o.changed();
  if(d.price){const price=d.price as Row,prior=detail.state.determinations.filter(x=>x.receipt_id===d.receiptId).at(-1),previous=(prior?.observations??[]) as Row[];
   const h=document.createElement('dt');h.textContent=`Reviewed exact unit price: ${price.numerator} / ${price.denominator}`;host.append(h);
   for(const observation of price.observations as Row[]){const old=previous.find(v=>v.ordinal===observation.ordinal),dd=document.createElement('dd');dd.textContent=`${displayExactInstant(String(observation.observedAt),o.zone())} · ${observation.value}${old&&old.observation_id!==observation.observationId?' · changed from '+old.value:''}`;host.append(dd);}
  }
 });};
 get<HTMLButtonElement>('[data-record]').onclick=()=>void o.act(async()=>{sync();if(!reviewed)throw Error('Review the current operation first.');const body=reviewed;await o.queue({path:'crude/indexed/'+field('kind').value,operationId:String(body.operationId),body});});
 return{async open(id:string){trade=id;generation++;detail=undefined;reviewed=undefined;dirty=false;root.hidden=false;o.host().append(root);get<HTMLFormElement>('[data-command]').reset();time.clear();due.clear();get('[data-preview]').replaceChildren();get('[data-ledger]').replaceChildren();field('businessDate').value=o.context().knowledgeMode==='retained'?String(o.retained()?.effectiveOn??''):dates.get(key())??'';sync();if(field('businessDate').value)await refresh();else get('[data-message]').textContent='Choose an operating business date to read receipts and cash.';},
 reset(){generation++;readScope='';detail=undefined;reviewed=undefined;dirty=false;root.hidden=true;document.getElementById('editor-shelf')!.append(root);},sync,unsaved:()=>dirty||!!reviewed};
}
