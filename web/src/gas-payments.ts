import {cloneRead} from './read-references.js';
import {renderRegularTable,tableFilterControls} from './regular-table.js';
import {trackEdits} from './edit-tracking.js';
import {zonedField} from './user-time.js';
import {userTime} from './user-time-display.js';
import {displayPaymentDate} from './payment-date.js';
import type {GasBillingWorkflow} from './gas-billing.js';
type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type Occurrence={slot:number;code:string;role:string;occurrence:number;deliveryFrom:string;deliveryTo:string;paymentAt:string;currency:string;minorUnits:number;recorded:string|null};
type Recorded={paymentId:string;slot:number;businessKey:string;revision:number;paidAt:string;currency:string;amount:string;allocations:{occurrence:number;amount:string}[]};
type View={expectedRevision:number;bindings:number;coverageFrom:string|null;coverageTo:string|null;canWrite:boolean;occurrences:Occurrence[];payments:Recorded[]};

const days=(from:string,to:string)=>Math.round((Date.parse(to+'T00:00:00Z')-Date.parse(from+'T00:00:00Z'))/86400000);
const exact=(text:string)=>/^-?[0-9]{1,24}([.][0-9]{1,18})?$/.test(text);
/** Minor units of a decimal string, or undefined when it has more places than the currency allows. */
function minor(text:string,places:number):bigint|undefined{
 if(!exact(text))return;const negative=text.startsWith('-'),[whole,fraction='']=text.replace('-','').split('.');
 if(fraction.length>places)return;const units=BigInt(whole!+fraction.padEnd(places,'0'));return negative?-units:units;
}
function decimal(units:bigint,places:number){
 const negative=units<0n,digits=(negative?-units:units).toString().padStart(places+1,'0');
 const text=places?digits.slice(0,-places)+'.'+digits.slice(-places):digits;return (negative?'-':'')+text.replace(/\.?0+$/,m=>m.includes('.')?'':m);
}
/**
 * A suggested allocation of an amount to the chosen occurrences, in proportion to the gas days each holds of this binding,
 * in whole minor units, the remainder on the last. It only fills the inputs for review: the allocation recorded is the one stated.
 */
export function splitByDays(amount:string,places:number,occurrences:{days:number}[]):string[]|undefined{
 const total=minor(amount,places),weight=occurrences.reduce((sum,o)=>sum+o.days,0);
 if(total===undefined||!occurrences.length||weight<=0||occurrences.some(o=>o.days<=0))return;
 let left=total;
 const shares=occurrences.map((o,i)=>{const share=i===occurrences.length-1?left:total*BigInt(o.days)/BigInt(weight);left-=share;return share;});
 // An occurrence may receive no part of a payment: a zero allocation cannot be recorded, so no split is suggested.
 return shares.some(share=>share===0n)?undefined:shares.map(share=>decimal(share,places));
}

/** Recorded payments of one binding of a gas trade: the cash paid, and the occurrences the person recording it allocates it to. */
export function setupGasPayments(host:HTMLElement,o:{api:Api;context:()=>Record<string,unknown>;tradeId:string;bindingId:string;actor:()=>string;zone:()=>string;workflow?:GasBillingWorkflow}){
 const root=document.createElement('section');root.className='gas-payments';root.dataset.ownControls='true';
 root.innerHTML=`<header class="operations-section-heading"><div><h3>Recorded payments</h3><p>Record cash paid or received against this binding's payment occurrences. A payment is recorded as stated and never moved between terms.</p></div><button class="secondary" type="button" data-payments="refresh">Refresh payments</button></header>
 <p data-payments="scope"></p>
 <form class="billing-form"><fieldset><legend>Payment</legend><div class="schedule-fields">
 <label>Payment<select data-payments="slot" required></select><small>The payment of this binding the cash settles.</small></label>
 <label>Payment reference<input data-payments="key" required maxlength="128" pattern="[A-Za-z0-9][A-Za-z0-9_.:/-]*"><small>Your remittance reference. Recording it again with other values makes a new revision.</small></label>
 <label>Paid at<input data-payments="paid" type="datetime-local" step="1" required><small>When the cash moved.</small></label>
 <label>Amount<input data-payments="amount" required inputmode="decimal"><small>Signed as the payment's direction: negative for cash we pay.</small></label></div></fieldset>
 <fieldset><legend>Allocation</legend><p>State the amount each occurrence receives. Their sum is the payment.</p><div data-payments="allocations"></div>
 <div class="operations-form-actions"><button type="button" class="secondary" data-payments="split">Suggest split by days</button><p data-payments="sum"></p></div></fieldset>
 <div class="operations-form-actions"><button data-payments="review">Review payment</button><p>Review the allocation before recording.</p></div></form>
 <p data-payments="message" role="status"></p><pre class="operation-review" data-payments="reviewed" hidden></pre><button type="button" data-payments="confirm" hidden></button>
 <section class="operations-activity"><header><h3>Payment occurrences</h3><p>This binding's occurrences and what its recorded payments allocate to each. What is still owed is in the trade's valuation.</p></header><div data-payments="occurrences"></div></section>
 <section class="operations-activity"><header><h3>Payments</h3><p>The latest revision of each recorded payment.</p></header><div data-payments="payments"></div></section>`;
 host.append(root);
 const get=<T extends HTMLElement>(name:string)=>root.querySelector<T>(`[data-payments="${name}"]`)!;
 const form=root.querySelector('form')!,message=get('message'),confirm=get<HTMLButtonElement>('confirm');
 const paidTime=zonedField(get<HTMLInputElement>('paid'),o.zone,o.api);
 const owner=o.actor(),workflow=o.workflow;
 let view:View|undefined,reviewed:Record<string,unknown>|undefined,busy=false,generation=0,disposed=false;
 const edits=trackEdits(form,[tableFilterControls],()=>workflow?.changed());
 function writable(){return !disposed&&o.actor()===owner&&!!view?.canWrite&&!!workflow&&!workflow.pending();}
 function sync(){
  const blocked=busy||workflow?.busy()===true;
  for(const control of form.querySelectorAll<HTMLInputElement|HTMLSelectElement|HTMLButtonElement>('input,select,button'))control.disabled=blocked||!writable();
  get<HTMLButtonElement>('refresh').disabled=blocked||!!workflow?.pending();
  get('refresh').textContent=edits.edited()?'Discard inputs & refresh':'Refresh payments';
  confirm.hidden=!reviewed;confirm.disabled=blocked||!writable();
 }
 const slotOccurrences=()=>view?.occurrences.filter(x=>String(x.slot)===get<HTMLSelectElement>('slot').value)??[];
 // The days of an occurrence this binding governs: an amended trade's binding keeps part of an occurrence.
 const held=(x:Occurrence)=>days(view?.coverageFrom&&view.coverageFrom>x.deliveryFrom?view.coverageFrom:x.deliveryFrom,view?.coverageTo&&view.coverageTo<x.deliveryTo?view.coverageTo:x.deliveryTo);
 const inputs=()=>[...get('allocations').querySelectorAll<HTMLInputElement>('input[data-occurrence]')];
 // A redraw keeps what was typed for an occurrence the payment still has.
 function drawAllocations(){
  const typed=new Map(inputs().map(i=>[i.dataset.occurrence,i.value])),chosen=new Map([...get('allocations').querySelectorAll<HTMLInputElement>('input[data-choose]')].map(c=>[c.dataset.choose,c.checked]));
  get('allocations').replaceChildren(...slotOccurrences().map(x=>{
   const label=document.createElement('label'),input=document.createElement('input'),choose=document.createElement('input');
   choose.type='checkbox';choose.dataset.choose=String(x.occurrence);choose.checked=chosen.get(String(x.occurrence))??true;choose.title='Include in a suggested split';
   input.dataset.occurrence=String(x.occurrence);input.inputMode='decimal';input.value=typed.get(String(x.occurrence))??'';
   label.append(choose,`Occurrence ${x.occurrence} · gas days ${x.deliveryFrom} to ${x.deliveryTo} · ${held(x)} held`,input);return label;}));
  total();
 }
 function total(){
  const places=slotOccurrences()[0]?.minorUnits??0,parts=inputs().map(i=>i.value.trim()).filter(Boolean).map(v=>minor(v,places));
  get('sum').textContent=parts.some(p=>p===undefined)?'An allocation is not an exact amount in this currency.':`Allocated ${decimal(parts.reduce<bigint>((a,b)=>a+b!,0n),places)} of ${get<HTMLInputElement>('amount').value||'0'}`;
 }
 async function read(){
  if(disposed||o.actor()!==owner)return;
  const epoch=++generation;busy=true;sync();
  try{
   const data=await o.api<View>('gas/payments/read',{context:o.context(),tradeId:o.tradeId,bindingId:o.bindingId});if(disposed||o.actor()!==owner||epoch!==generation)return;
   view=data;
   get('scope').textContent=data.bindings>1?`This trade holds terms for ${data.bindings} periods; this binding governs ${data.coverageFrom?'gas days from '+data.coverageFrom:'its first gas days'}${data.coverageTo?' before '+data.coverageTo:' onward'}.`:'';
   const select=get<HTMLSelectElement>('slot'),previous=select.value,slots=[...new Map(data.occurrences.map(x=>[x.slot,x.code])).entries()];
   select.replaceChildren(new Option('Choose…',''),...slots.map(([slot,code])=>new Option(code,String(slot))));if(slots.some(([slot])=>String(slot)===previous))select.value=previous;
   drawAllocations();
   renderRegularTable(get('occurrences'),'gas-payment-occurrences:'+o.tradeId+':'+o.bindingId,o.tradeId,['Payment','Occurrence','Gas days from','Gas days to','Payment due','Currency','Recorded'],
    data.occurrences.map(x=>[x.code,String(x.occurrence),x.deliveryFrom,x.deliveryTo,displayPaymentDate(x.paymentAt),x.currency,x.recorded??'']),[1,6],()=>busy);
   const code=(slot:number)=>data.occurrences.find(x=>x.slot===slot)?.code??String(slot);
   renderRegularTable(get('payments'),'gas-payments:'+o.tradeId+':'+o.bindingId,o.tradeId,['Payment','Reference','Revision','Paid at','Amount','Currency','Allocation'],
    data.payments.map(p=>[code(p.slot),p.businessKey,String(p.revision),userTime(p.paidAt,o.zone()),p.amount,p.currency,p.allocations.map(a=>`${a.occurrence}: ${a.amount}`).join(', ')]),[2,4],()=>busy);
   if(!workflow?.pending())message.textContent=data.canWrite?'Choose a payment, state the cash and its allocation, then review.':'Payments are read only in this context.';
  }catch(error){if(!disposed&&epoch===generation){view=undefined;message.textContent=String(error);}}
  finally{busy=false;if(!disposed)sync();}
 }
 function changed(){generation++;reviewed=undefined;get('reviewed').hidden=true;total();sync();}
 form.addEventListener('input',changed);form.addEventListener('change',event=>{if(event.target===get('slot')){for(const i of inputs())i.value='';drawAllocations();}changed();});
 get('split').onclick=()=>{
  const chosen=slotOccurrences().filter(x=>root.querySelector<HTMLInputElement>(`[data-choose="${x.occurrence}"]`)?.checked);
  const split=splitByDays(get<HTMLInputElement>('amount').value.trim(),chosen[0]?.minorUnits??0,chosen.map(x=>({days:held(x)})));
  if(!split){message.textContent='State an exact amount and choose occurrences with held gas days to suggest a split.';return;}
  for(const input of inputs())input.value='';chosen.forEach((x,i)=>{get('allocations').querySelector<HTMLInputElement>(`input[data-occurrence="${x.occurrence}"]`)!.value=split[i]!;});
  changed();message.textContent='A suggested split by gas days. Review each amount; the allocation recorded is the one stated.';
 };
 form.onsubmit=event=>{
  event.preventDefault();if(!view||!writable()||busy)return;changed();
  const slot=slotOccurrences()[0],allocations=inputs().filter(i=>i.value.trim()).map(i=>({occurrence:Number(i.dataset.occurrence),amount:i.value.trim()}));
  if(!slot||!allocations.length){message.textContent='Allocate the payment to at least one occurrence.';return;}
  const body={context:cloneRead(o.context()),tradeId:o.tradeId,bindingId:o.bindingId,expectedRevision:view.expectedRevision,slot:slot.slot,
   businessKey:get<HTMLInputElement>('key').value.trim(),currency:slot.currency,amount:get<HTMLInputElement>('amount').value.trim(),allocations};
  const token=generation,zone=o.zone();busy=true;sync();
  void(async()=>{try{
   const paidAt=await paidTime.instant();
   if(token!==generation||!writable()||zone!==o.zone()||JSON.stringify(body.context)!==JSON.stringify(o.context()))throw Error('The payment or context changed while resolving its paid time. Review it again.');
   reviewed={...body,paidAt};const review=get('reviewed');review.hidden=false;
   review.replaceChildren(userTime(paidAt,o.zone(),`${slot.code} · ${body.businessKey} · paid `,`\nAmount ${body.amount} ${slot.currency}\n`+allocations.map(a=>`Occurrence ${a.occurrence}: ${a.amount}`).join('\n')));
   confirm.textContent='Record reviewed payment';confirm.hidden=false;message.textContent='Review the amount and allocation, then record.';
  }catch(error){if(!disposed)message.textContent=String(error);}finally{busy=false;if(!disposed)sync();}})();
 };
 confirm.onclick=()=>{
  if(!reviewed||!writable()||busy||!workflow||workflow.busy())return;
  const command={path:'gas/payments/record',operationId:crypto.randomUUID(),body:cloneRead(reviewed),label:'Gas payment'};
  busy=true;sync();
  void(async()=>{try{await workflow.queue(command);}catch(error){if(!disposed)message.textContent=String(error);}finally{busy=false;if(!disposed){reviewed=undefined;get('reviewed').hidden=true;sync();}}})();
 };
 function refresh(discard:boolean){if(discard){form.reset();paidTime.clear();edits.clear();}changed();return read();}
 get('refresh').onclick=()=>{if(busy||workflow?.busy()||workflow?.pending())return;void refresh(edits.edited());};
 if(workflow?.pending())message.textContent='A trade request awaits its original outcome. Use Check status or Retry above this workspace.';
 void read();
 return {sync,refresh,unsaved:()=>edits.edited(),destroy(){disposed=true;generation++;root.remove();}};
}
