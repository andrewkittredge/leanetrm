import {renderRegularTable} from './regular-table.js';
import {displayInstant} from './market-view.js';
import {zonedInput} from './user-time.js';
type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type Clock={catalogId:string;revisionId:string;code:string};
type Entity={id:string;code:string;name:string;revision:number};
type Series={id:string;code:string;prefix:string;width:number;firstNumber:number;firstNumberText:string;clock:Clock;legalEntity:Entity|null};
type SeriesDirectory={working:boolean;canEdit:boolean;series:Series[];entities:Entity[];clocks:Clock[]};
type Details={id:string;partyKind:string;partyId:string;revision:number;effectiveAt:string;addressLines:string[];countryCode:string;invoiceContact:string;taxRegistration:string|null};
type Party={kind:string;id:string;code:string;name:string;revision:number};
type DetailsDirectory={working:boolean;canEdit:boolean;details:Details[];parties:Party[]};
type Options={api:Api;act:(work:()=>Promise<void>)=>Promise<void>;source:()=>string;busy:()=>boolean;zone:()=>string};

const element=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;return n;};
const clockKey=(c:Clock)=>JSON.stringify([c.catalogId,c.revisionId,c.code]);
const kinds:Record<string,string>={legal_entity:'Legal entity',counterparty:'Counterparty'};

// One editor card: a summary of the retained records, and on working data for an authorized account a form that saves one record.
// A retry of the same record keeps its operation, so an interrupted save is answered with its first outcome.
function card<D extends {working:boolean;canEdit:boolean}>(o:Options,id:string,intro:string,read:string,write:string,action:string,
 summarize:(host:HTMLElement,d:D)=>void,fields:(add:<T extends HTMLElement>(label:string,field:T,name:string)=>T,d:D)=>()=>Promise<unknown>,saved:(result:Record<string,unknown>)=>string){
 const root=document.getElementById(id)!,summary=element('div'),editor=element('div'),message=element('p');
 message.setAttribute('role','status');message.dataset.setup=`${id}-message`;root.append(element('p',intro),summary,editor,message);
 let generation=0,dirty=false,retained:{key:string;operationId:string}|undefined;
 const reset=()=>{generation++;dirty=false;retained=undefined;summary.replaceChildren();editor.replaceChildren();message.textContent='';};
 async function load(){
  const request=++generation,snapshotId=o.source();
  const d=await o.api<D>(read,{snapshotId});if(request!==generation||o.source()!==snapshotId)return;
  dirty=false;summary.replaceChildren();editor.replaceChildren();
  const host=element('div');summary.append(host);summarize(host,d);
  if(!d.working||!d.canEdit)return;
  const open=element('button',action);open.type='button';open.className='secondary';open.dataset.setup=`${id}-new`;summary.append(open);
  open.onclick=()=>{
   const f=element('form');f.className='card';f.dataset.setup=`${id}-form`;f.append(element('h3',action));
   const box=element('div');box.className='schedule-fields';f.append(box);
   const add=<T extends HTMLElement>(label:string,field:T,name:string)=>{field.dataset.setupField=name;const l=element('label',label);l.append(field);box.append(l);return field;};
   const record=fields(add,d);
   const submit=element('button','Save');submit.type='submit';
   const cancel=element('button','Cancel');cancel.type='button';cancel.className='secondary';cancel.onclick=()=>{dirty=false;retained=undefined;editor.replaceChildren();};
   f.append(submit,cancel);editor.replaceChildren(f);f.oninput=f.onchange=()=>{dirty=true;};
   f.onsubmit=e=>{e.preventDefault();void o.act(async()=>{
    if(!f.reportValidity())return;
    const value=await record(),key=JSON.stringify(value);if(retained?.key!==key)retained={key,operationId:crypto.randomUUID()};
    const result=await o.api<Record<string,unknown>>(write,{operationId:retained.operationId,record:value});
    if(request!==generation)return;retained=undefined;await load();message.textContent=saved(result);
   });};
  };
 }
 return {load,reset,edited:()=>dirty};
}

// Every choice starts empty: saving states it, and nothing is chosen for the person.
function choose<T>(values:T[],value:(x:T)=>string,label:(x:T)=>string,prompt:string){
 const s=element('select');s.required=true;s.append(new Option(prompt,'',true,true));for(const x of values)s.append(new Option(label(x),value(x)));return s;
}
function input(type:string,required=true){const i=element('input');i.type=type;i.required=required;return i;}

/** Counterparty document series and billing details (D523): what numbers and addresses a counterparty document. */
export function setupDocumentSetup(o:Options){
 const series=card<SeriesDirectory>(o,'document-series','Each series numbers one legal entity’s counterparty documents without gaps and dates them on one published clock. A series never changes; a new format is a new series.',
  'desk/document-series/read','desk/document-series','Create series',
  (host,d)=>renderRegularTable(host,'document-series',o.source(),['Code','Legal entity','First number','Clock'],d.series.map(x=>[
   x.code,x.legalEntity?.name??'',x.firstNumberText,x.clock.code]),[],o.busy),
  (add,d)=>{
   const code=add('Code · permanent',input('text'),'code');code.pattern='[a-z][a-z0-9_]{0,47}';
   const entity=add('Legal entity',choose(d.entities,e=>e.id,e=>`${e.name} · ${e.code}`,'Choose a legal entity'),'entity');
   const prefix=add('Prefix',input('text',false),'prefix');prefix.pattern='[A-Z0-9/\\-]{0,16}';
   const width=add('Digits',input('number'),'width');width.min='1';width.max='12';
   const first=add('First number',input('number'),'first');first.min='1';
   const clock=add('Clock for document dates',choose(d.clocks,clockKey,c=>c.code,'Choose a published clock'),'clock');
   return async()=>({code:code.value,legalEntityId:entity.value,prefix:prefix.value,width:Number(width.value),firstNumber:Number(first.value),
    clock:d.clocks.find(c=>clockKey(c)===clock.value)});
  },result=>`Saved series ${result.code}.`);
 const details=card<DetailsDirectory>(o,'billing-details','The address, contact and tax registration printed for each party, effective from a time. A document prints the revision in force when it is issued.',
  'desk/billing-details/read','desk/billing-details','Record billing details',
  (host,d)=>{
   const name=(x:Details)=>d.parties.find(p=>p.kind===x.partyKind&&p.id===x.partyId)?.name??x.partyId;
   renderRegularTable(host,'billing-details',o.source(),['Party','Kind','Revision',`Effective · ${o.zone()}`,'Address','Country','Contact','Tax registration'],d.details.map(x=>[
    name(x),kinds[x.partyKind]??x.partyKind,String(x.revision),displayInstant(x.effectiveAt,o.zone()),x.addressLines.join(', '),x.countryCode,x.invoiceContact,x.taxRegistration??'']),[2],o.busy);
  },
  (add,d)=>{
   const party=add('Party',choose(d.parties,p=>JSON.stringify([p.kind,p.id]),p=>`${kinds[p.kind]??p.kind} · ${p.name}`,'Choose a party'),'party');
   const effectiveInput=add(`Effective from · ${o.zone()}`,input('datetime-local'),'effective'),effective=zonedInput(effectiveInput,o.zone,o.api);
   const address=add('Address · one line each, up to six',element('textarea'),'address');address.required=true;
   const country=add('Country code',input('text'),'country');country.pattern='[A-Z]{2}';
   const contact=add('Invoice contact',input('text'),'contact');contact.maxLength=200;
   const tax=add('Tax registration · optional',input('text',false),'tax');tax.maxLength=100;
   return async()=>{
    const [kind,id]=JSON.parse(party.value) as [string,string];
    return {partyKind:kind,partyId:id,effectiveAt:await effective.instant(),addressLines:address.value.split('\n').map(line=>line.trim()).filter(Boolean),
     countryCode:country.value,invoiceContact:contact.value.trim(),taxRegistration:tax.value.trim()||null,
     expectedRevision:Math.max(0,...d.details.filter(x=>x.partyKind===kind&&x.partyId===id).map(x=>x.revision))};
   };
  },result=>`Saved billing details revision ${result.revision}.`);
 return {
  async load(){await Promise.all([series.load(),details.load()]);},
  reset(){series.reset();details.reset();},
  edited:()=>series.edited()||details.edited()
 };
}
