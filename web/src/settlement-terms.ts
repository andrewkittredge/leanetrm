import {renderRegularTable} from './regular-table.js';
type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type Clock={catalogId:string;revisionId:string;code:string};
type Agreement={id:string;code:string;name:string;revision:number};
type Terms={id:string;agreementCode:string;revision:number;agreementId:string;effectiveMonth:string;procedure:string;scopePolicy:string;products:string[];
 dueGrouping:string;clock:Clock|null;taxTreatment:string};
type Directory={procedures:string[];dueGroupings:string[];products:string[];scopePolicy:string;taxTreatment:string;working:boolean;canEdit:boolean;
 agreements:Agreement[];clocks:Clock[];terms:Terms[]};

// The backend's own terms in the reader's words; a term this editor does not know is shown as the backend named it.
const procedures:Record<string,string>={gross_each_payee_invoices_v1:'Each party invoices what it is owed',net_we_issue_v1:'One net statement, issued by us',
 net_counterparty_issues_v1:'One net statement, issued by the counterparty'};
const groupings:Record<string,string>={due_instant_v1:'By due instant',due_date_in_zone_v1:'By local due date'};
const taxes:Record<string,string>={no_tax_lines_v1:'No tax lines'};
const products:Record<string,string>={physical_gas:'Physical gas'};
const named=(names:Record<string,string>,code:string)=>names[code]??code;
const element=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;return n;};
const monthName=(value:string)=>new Intl.DateTimeFormat('en',{month:'long',year:'numeric',timeZone:'UTC'}).format(new Date(value+'T00:00:00Z'));
const clockKey=(c:Clock)=>JSON.stringify([c.catalogId,c.revisionId,c.code]);

/** Settlement terms of each agreement (D512): retained revisions, and an explicit form an agreement manager records them through. */
export function setupSettlementTerms(o:{api:Api;act:(work:()=>Promise<void>)=>Promise<void>;source:()=>string;busy:()=>boolean;zone:()=>string}){
 const root=document.getElementById('settlement-terms')!,summary=element('div'),editor=element('div'),message=element('p');
 const intro=element('p','How each agreement’s gas cash is stated, netted and documented, from a delivery month on. Statements read these terms.');
 message.setAttribute('role','status');message.dataset.terms='message';root.append(intro,summary,editor,message);
 let generation=0,dirty=false,retained:{key:string;operationId:string}|undefined;
 const reset=()=>{generation++;dirty=false;retained=undefined;summary.replaceChildren();editor.replaceChildren();message.textContent='';};
 async function load(){
  const request=++generation,snapshotId=o.source();
  const d=await o.api<Directory>('desk/settlement-terms/read',{snapshotId});if(request!==generation||o.source()!==snapshotId)return;
  dirty=false;summary.replaceChildren();editor.replaceChildren();
  const agreementName=(code:string)=>{const a=d.agreements.find(x=>x.code===code);return a?`${a.name} · ${code}`:code;};
  const host=element('div');summary.append(host);
  renderRegularTable(host,'settlement-terms',snapshotId,['Agreement','Revision','From','Procedure','Due grouping','Tax'],d.terms.map(t=>[
   agreementName(t.agreementCode),String(t.revision),monthName(t.effectiveMonth),named(procedures,t.procedure),
   named(groupings,t.dueGrouping)+(t.clock?` · ${t.clock.code}`:''),named(taxes,t.taxTreatment)]),[1],o.busy);
  if(!d.working||!d.canEdit)return;
  const record=element('button','Record terms');record.type='button';record.className='secondary';record.dataset.terms='record';record.onclick=()=>form(d);
  summary.append(record);
  function form(d:Directory){
   const f=element('form');f.className='card';f.dataset.terms='form';f.append(element('h3','Settlement terms revision'));
   const fields=element('div');fields.className='schedule-fields';f.append(fields);
   const add=<T extends HTMLElement>(label:string,field:T,name:string)=>{field.dataset.termsField=name;const l=element('label',label);l.append(field);fields.append(l);return field;};
   // Every choice starts empty: saving states it, and nothing is chosen for the person.
   const choose=<T,>(values:T[],value:(x:T)=>string,label:(x:T)=>string,prompt:string)=>{const s=element('select');s.required=true;
    s.append(new Option(prompt,'',true,true));for(const x of values)s.append(new Option(label(x),value(x)));return s;};
   const agreement=add('Agreement',choose(d.agreements,a=>a.id,a=>`${a.name} · ${a.code} · revision ${a.revision}`,'Choose an agreement'),'agreement');
   const month=add('Governs delivery months from',element('input'),'month');month.type='month';month.required=true;
   const procedure=add('Procedure',choose(d.procedures,x=>x,x=>named(procedures,x),'Choose who documents what'),'procedure');
   const grouping=add('Due grouping',choose(d.dueGroupings,x=>x,x=>named(groupings,x),'Choose how due amounts group'),'grouping');
   const clock=add('Clock for local due dates',choose(d.clocks,clockKey,c=>c.code,'Choose a published clock'),'clock');
   const clockLabel=clock.closest('label')!;
   const local=()=>grouping.value==='due_date_in_zone_v1';
   const syncClock=()=>{clockLabel.hidden=!local();clock.required=local();if(!local())clock.value='';};syncClock();
   fields.append(element('p',`Products: ${d.products.map(p=>named(products,p)).join(', ')} · ${named(taxes,d.taxTreatment)}`));
   const submit=element('button','Save terms');submit.type='submit';
   const cancel=element('button','Cancel');cancel.type='button';cancel.className='secondary';cancel.onclick=()=>{dirty=false;retained=undefined;editor.replaceChildren();};
   f.append(submit,cancel);editor.replaceChildren(f);
   f.oninput=f.onchange=()=>{dirty=true;syncClock();};
   f.onsubmit=e=>{e.preventDefault();void o.act(async()=>{
    if(!f.reportValidity())return;
    const chosen=d.agreements.find(a=>a.id===agreement.value)!,picked=d.clocks.find(c=>clockKey(c)===clock.value);
    const record={agreementId:chosen.id,effectiveMonth:month.value+'-01',procedure:procedure.value,scopePolicy:d.scopePolicy,products:d.products,
     dueGrouping:grouping.value,clock:local()&&picked?picked:null,taxTreatment:d.taxTreatment,
     expectedRevision:Math.max(0,...d.terms.filter(t=>t.agreementCode===chosen.code).map(t=>t.revision))};
    // A retry of the same record keeps its operation, so an interrupted save is answered with its first outcome.
    const key=JSON.stringify(record);if(retained?.key!==key)retained={key,operationId:crypto.randomUUID()};
    const result=await o.api<{revision:number}>('desk/settlement-terms',{operationId:retained.operationId,record});
    if(request!==generation)return;retained=undefined;await load();message.textContent=`Saved terms revision ${result.revision}.`;
   });};
  }
 }
 return {load,reset,edited:()=>dirty};
}
