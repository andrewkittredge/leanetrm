import {renderDataGrid,emptyGridLayout,type GridHandle,type GridLayout} from './data-grid.js';
import {cloneRead} from './read-references.js';
import {renderCounterpartyDocument,printCounterpartyDocument,documentLabels,type IssuedDocument} from './counterparty-document.js';
type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type Read={month:string;documents:IssuedDocument[];later:string[]};

const named=(names:Record<string,string>,code:string)=>names[code]??code;
const node=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string,css?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;if(css)n.className=css;return n;};
const monthName=(value:string)=>new Intl.DateTimeFormat('en',{month:'long',year:'numeric',timeZone:'UTC'}).format(new Date(value+'T00:00:00Z'));

/** Counterparty documents of one delivery month (D523), exactly as issued, each openable and printable. */
export function setupSettlementDocuments(root:HTMLElement,o:{api:Api;context:()=>Record<string,unknown>;busy:()=>boolean}){
 let epoch=0,read:Read|undefined,grid:GridHandle|undefined,layout:GridLayout=emptyGridLayout();
 root.replaceChildren();root.classList.add('settlement-documents');
 const form=node('form',undefined,'statements-form'),label=node('label','Delivery month'),month=node('input'),go=node('button','Read documents');
 form.noValidate=true;month.type='month';month.dataset.documents='month';go.type='submit';go.dataset.documents='read';label.append(month);form.append(label,go);
 const message=node('p',undefined,'statements-message');message.dataset.documents='message';message.setAttribute('role','status');
 const list=node('section',undefined,'statements-list'),detail=node('section',undefined,'statements-detail');detail.dataset.documents='detail';
 root.append(node('p','Invoices, credit notes and net statements issued to counterparties. A document records which trade bills it covers; it is not proof of payment.','statements-intro'),
  form,message,list,detail);

 const gasContext=()=>({...cloneRead(o.context()),convention:'physical_gas_fixed_quantity_v4'});
 function clear(){if(grid){if(grid.ready())layout=grid.layout();grid.destroy();grid=undefined;}list.replaceChildren();detail.replaceChildren();}
 function show(){
  clear();const documents=read!.documents;
  message.textContent=(documents.length?`${documents.length} ${documents.length===1?'document':'documents'} for ${monthName(read!.month)}. Open one to read or print it.`
   :`No document is issued for ${monthName(read!.month)}.`)+(read!.later.length?` Documents of ${read!.later.join(', ')} take effect after the selected business time.`:'');
  if(!documents.length)return;
  const host=node('div');host.dataset.documentsTable='documents';host.setAttribute('aria-label','Documents');list.append(host);
  const rows=documents.map(d=>[d.number,named(documentLabels,d.label),d.documentDate,d.counterparty.name,`${d.agreement.name} · ${d.agreement.code}`,d.currency.code.toUpperCase(),
   d.totals.receive,d.totals.pay,d.totals.net??'',d.ordinal===1?'Original':`Adjustment ${d.ordinal-1}`,d.issuedAfterDue?'After due':'']);
  grid=renderDataGrid(host,'settlement-documents',JSON.stringify(['documents',read!.month]),
   ['Number','Document','Date','Counterparty','Agreement','Currency','Receive','Pay','Net','Sequence','Timing'],rows,[6,7,8],o.busy,{
    keys:['number','label','date','counterparty','agreement','currency','receive','pay','net','sequence','timing'],rowKeys:documents.map(d=>d.id),
    searchText:rows.map(row=>row.join(' ')),pageSize:rows.length>25?25:undefined,rowHeight:41,layout,onLayout:next=>{layout=next;},stretch:true,
    onRowOpen:index=>{open(index);return true;},onRowSelect:index=>{open(index);return true;}});
 }
 function open(index:number){
  const d=read!.documents[index],article=renderCounterpartyDocument(d,d.number),print=node('button','Print');
  print.type='button';print.className='secondary';print.dataset.documents='print';print.onclick=()=>printCounterpartyDocument(article);
  detail.replaceChildren(print,article,node('p',`Reviewed: ${d.evidence} · content digest ${d.contentDigest}`,'document-evidence'));
 }
 async function load(){
  if(!month.value){message.textContent='Choose a delivery month.';return;}
  const ticket=++epoch;message.textContent='Reading documents…';
  try{
   const value=await o.api<Read>('settlements/documents/read',{context:gasContext(),month:month.value+'-01',legalEntityId:null,counterpartyId:null});
   if(ticket!==epoch)return;read=value;show();
  }catch(error){if(ticket===epoch){read=undefined;clear();message.textContent=error instanceof Error?error.message:String(error);}}
 }
 function forget(){epoch++;read=undefined;clear();message.textContent='';}
 form.onsubmit=event=>{event.preventDefault();if(!o.busy())void load();};
 month.onchange=forget;
 return {
  // A changed header context invalidates what was read; nothing is read again until the person asks.
  reset:forget,
  async load(){if(month.value)await load();},
  sync(){go.disabled=o.busy();month.disabled=o.busy();}
 };
}
