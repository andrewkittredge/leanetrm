import {renderDataGrid,emptyGridLayout,type GridHandle,type GridLayout} from './data-grid.js';
import {cloneRead} from './read-references.js';
import {displayInstant} from './market-view.js';
import {renderCounterpartyDocument,documentLabels,type DocumentModel} from './counterparty-document.js';
type Api=<T>(path:string,body?:unknown)=>Promise<T>;
type Party={id:string;code:string|null;name:string|null};
type Terms={revision:number;effectiveMonth:string;procedure:string;dueGrouping:string;nets:boolean};
type Line={tradeId:string;billId:string;billOrdinal:number;direction:string;dueAt:string;dueGroup:string|null;amount:string;currency:string;documentNumber:string|null};
type DueRow={currency:string;dueGroup:string;receive:string;pay:string;net:string|null};
type Exception={tradeId:string;code:string;detail:string|null};
type NotCovered={tradeId:string;cashSlot:number;code:string;reason:string};
type Currency={catalogId:string;revisionId:string;code:string};
type Summary={id:string;number:string;kind:string;label:string;ordinal:number;previousId:string|null;currency:string;documentDate:string;issuedAfterDue:boolean;
 totals:{receive:string;pay:string;net:string|null}};
type Next={currency:Currency;kind:string;ordinal:number;previousId:string|null;refusal:string|null};
type Scope={legalEntity:Party;counterparty:Party;agreement:{code:string;name:string|null}|null;state:string;refusal:string|null;terms:Terms|null;
 lines:Line[];dueRows:DueRow[];exceptions:Exception[];notCovered:NotCovered[];documents:Summary[];next:Next[];canIssue:boolean};
type Read={month:string;scopes:Scope[]};
type Series={id:string;code:string;prefix:string;legalEntity:{id:string}|null};
type Draft={document:DocumentModel;nextNumber:string;previewHash:string;contentDigest:string};
type TableName='scopes'|'due'|'lines'|'exceptions'|'not-covered'|'documents';

// The backend's own terms in the reader's words. A term this screen does not know is shown exactly as the backend named it.
const named=(names:Record<string,string>,code:string|null)=>code===null?'':names[code]??code;
const states:Record<string,string>={ready:'Ready',incomplete:'Incomplete',refused:'Refused',documented:'Documented',adjustment_due:'Adjustment due'};
const reasons:Record<string,string>={
 agreement_unresolved:'A trade of these parties has no admitted agreement',bill_spans_agreements:'A trade bill spans agreements',
 settlement_terms_required:'No settlement terms govern this month for gas',currency_revision_mismatch:'One currency appears under two reference revisions',
 settlement_clock_coverage:'A due instant is outside the terms’ clock coverage',
 trade_bill_missing:'The trade’s monthly bill is not issued',trade_adjustment_pending:'Determinations await the trade’s adjustment note',
 settlement_statement_later_document:'A document of this month takes effect after the selected business time',
 settlement_terms_changed_after_issue:'The terms change the election of documents already issued',
 settlement_statement_incomplete:'Every trade’s monthly bill must be issued before the original'};
const procedures:Record<string,string>={gross_each_payee_invoices_v1:'Each party invoices what it is owed',net_we_issue_v1:'One net statement, issued by us',
 net_counterparty_issues_v1:'One net statement, issued by the counterparty'};
const groupings:Record<string,string>={due_instant_v1:'By due instant',due_date_in_zone_v1:'By local due date'};
const uncovered:Record<string,string>={payment_kind:'Charges and cash-outs have no daily determination',stage:'Receipt and fuel stages are not billed',
 rights:'An exercise or swing right governs it',index_convention:'Its index convention is retired'};
const node=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string,css?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;if(css)n.className=css;return n;};

/** Counterparty settlement statements of one delivery month (D515), and the next counterparty document of each (D523). The backend
 * assembles, totals and numbers everything; this view draws its reads and sends the reviewed issue. */
export function setupSettlementStatements(root:HTMLElement,o:{api:Api;context:()=>Record<string,unknown>;zone:()=>string;busy:()=>boolean}){
 let epoch=0,read:Read|undefined,selected:number|undefined,retained:{key:string;operationId:string}|undefined;
 const tables=new Map<TableName,GridHandle>(),layouts=new Map<string,GridLayout>();
 root.replaceChildren();root.classList.add('settlement-statements');
 const form=node('form',undefined,'statements-form'),label=node('label','Delivery month'),month=node('input'),go=node('button','Read statements');
 form.noValidate=true;month.type='month';month.dataset.statements='month';go.type='submit';go.dataset.statements='read';label.append(month);form.append(label,go);
 const message=node('p',undefined,'statements-message');message.dataset.statements='message';message.setAttribute('role','status');
 const list=node('section',undefined,'statements-list'),detail=node('section',undefined,'statements-detail');detail.dataset.statements='detail';
 root.append(node('p','Each statement totals the gas trade bills already issued under one agreement. It records nothing and is not proof of payment.','statements-intro'),form,message,list,detail);

 const gasContext=()=>({...cloneRead(o.context()),convention:'physical_gas_fixed_quantity_v4'});
 // A due group is a local date, or an exact instant whose fraction is trimmed to what the browser parses.
 const due=(value:string|null)=>value===null?'':/^\d{4}-\d{2}-\d{2}$/.test(value)?value:displayInstant(value.replace(/(\.\d{3})\d+/,'$1'),o.zone());
 const party=(p:Party)=>p.name??p.code??p.id;
 const monthName=(value:string)=>new Intl.DateTimeFormat('en',{month:'long',year:'numeric',timeZone:'UTC'}).format(new Date(value+'T00:00:00Z'));

 function clear(name:TableName){const grid=tables.get(name);if(!grid)return;if(grid.ready())layouts.set(name,grid.layout());grid.destroy();tables.delete(name);}
 function table(name:TableName,parent:HTMLElement,title:string,headers:string[],keys:string[],rows:string[][],rowKeys:string[],numeric:number[],open?:(index:number)=>boolean){
  clear(name);const section=node('section',undefined,'statements-table'),host=node('div');host.dataset.statementsTable=name;host.setAttribute('aria-label',title);
  section.append(node('h4',title),host);parent.append(section);
  tables.set(name,renderDataGrid(host,'statements-'+name,JSON.stringify([name,read?.month,selected]),headers,rows,numeric,o.busy,{
   // The app's grid rows are 41 px (10 px padding around a 20 px line, and a border), so a short table shows every row.
   keys,rowKeys,searchText:rows.map(row=>row.join(' ')),pageSize:rows.length>25?25:undefined,rowHeight:41,layout:layouts.get(name)??emptyGridLayout(),
   onLayout:next=>layouts.set(name,next),stretch:true,...open?{onRowOpen:open,onRowSelect:open}:{}}));
 }
 function showList(){
  for(const name of ['due','lines','exceptions','not-covered','documents'] as const)clear(name);detail.replaceChildren();list.replaceChildren();
  const scopes=read!.scopes;
  if(!scopes.length){message.textContent=`No gas statement has activity in ${monthName(read!.month)}.`;return;}
  message.textContent=`${scopes.length} ${scopes.length===1?'statement':'statements'} for ${monthName(read!.month)}. Open one to see its totals and lines.`;
  table('scopes',list,'Statements',['Legal entity','Counterparty','Agreement','State','Reason','Procedure','Due grouping'],
   ['entity','counterparty','agreement','state','reason','procedure','grouping'],
   scopes.map(s=>[party(s.legalEntity),party(s.counterparty),s.agreement?[s.agreement.name,s.agreement.code].filter(Boolean).join(' · '):'',named(states,s.state),
    named(reasons,s.refusal),s.terms?named(procedures,s.terms.procedure):'',s.terms?named(groupings,s.terms.dueGrouping):'']),
   scopes.map((s,i)=>`${s.legalEntity.id}:${s.counterparty.id}:${s.agreement?.code??i}`),[],index=>{showDetail(index);return true;});
 }
 function showDetail(index:number){
  selected=index;const s=read!.scopes[index];
  for(const name of ['due','lines','exceptions','not-covered','documents'] as const)clear(name);detail.replaceChildren();
  const heading=node('header',undefined,'statements-detail-heading');
  heading.append(node('h3',`${party(s.counterparty)} · ${s.agreement?.code??'No agreement'}`),
   node('p',[named(states,s.state),named(reasons,s.refusal),s.terms?`Terms revision ${s.terms.revision} · from ${monthName(s.terms.effectiveMonth)}`:''].filter(Boolean).join(' · ')));
  detail.append(heading);
  if(s.dueRows.length)table('due',detail,'Due',['Currency','Due','Receive','Pay','Net'],['currency','due','receive','pay','net'],
   s.dueRows.map(r=>[r.currency.toUpperCase(),due(r.dueGroup),r.receive,r.pay,r.net??'']),s.dueRows.map(r=>`${r.currency}:${r.dueGroup}`),[2,3,4]);
  if(s.lines.length)table('lines',detail,'Lines',['Trade','Document','Direction','Due','Amount','Currency','Counterparty document'],
   ['trade','document','direction','due','amount','currency','counterparty-document'],
   s.lines.map(l=>[l.tradeId,l.billOrdinal===1?'Monthly bill':`Adjustment note ${l.billOrdinal-1}`,l.direction==='receive'?'Receive':l.direction==='pay'?'Pay':l.direction,
    due(l.dueGroup??l.dueAt),l.amount,l.currency.toUpperCase(),l.documentNumber??'']),s.lines.map(l=>`${l.billId}:${l.direction}:${l.dueAt}`),[4]);
  if(s.documents.length)table('documents',detail,'Counterparty documents',['Number','Document','Sequence','Date','Currency','Receive','Pay','Net'],
   ['number','label','sequence','date','currency','receive','pay','net'],
   s.documents.map(d=>[d.number,named(documentLabels,d.label),d.ordinal===1?'Original':`Adjustment ${d.ordinal-1}`,d.documentDate,d.currency.toUpperCase(),
    d.totals.receive,d.totals.pay,d.totals.net??'']),s.documents.map(d=>d.id),[5,6,7]);
  if(s.exceptions.length)table('exceptions',detail,'Exceptions',['Trade','Exception','Detail'],['trade','code','detail'],
   s.exceptions.map(e=>[e.tradeId,named(reasons,e.code),e.detail??'']),s.exceptions.map(e=>`${e.tradeId}:${e.code}`),[]);
  if(s.notCovered.length)table('not-covered',detail,'Payments not covered',['Trade','Slot','Payment','Reason'],['trade','slot','payment','reason'],
   s.notCovered.map(p=>[p.tradeId,String(p.cashSlot),p.code,named(uncovered,p.reason)]),s.notCovered.map(p=>`${p.tradeId}:${p.cashSlot}`),[1]);
  if(s.next.length)nextDocuments(s,index);
 }
 // The statement names the next document of each currency. On working data, a settlement officer previews it in a chosen series
 // and issues exactly what was reviewed.
 function nextDocuments(s:Scope,index:number){
  const section=node('section',undefined,'statements-next');section.dataset.statements='next';section.append(node('h4','Next counterparty document'));detail.append(section);
  for(const n of s.next){
   const what=`${named(documentLabels,n.kind)} in ${n.currency.code.toUpperCase()} · ${n.ordinal===1?'original':`adjustment ${n.ordinal-1}`}`;
   section.append(node('p',n.refusal?`${what} · ${named(reasons,n.refusal)}`:what));
   if(!s.canIssue||n.refusal)continue;
   const form=node('form',undefined,'statements-issue'),label=node('label','Document series'),series=node('select'),preview=node('button','Preview document');
   const status=node('p',undefined,'statements-message'),draftHost=node('div');
   form.noValidate=true;series.required=true;series.dataset.statements='series';preview.type='submit';preview.dataset.statements='preview';status.dataset.statements='issue-message';
   status.setAttribute('role','status');label.append(series);form.append(label,preview);section.append(form,status,draftHost);
   series.append(new Option('Choose a series','',true,true));
   const snapshotId=o.context().snapshotId;
   void o.api<{series:Series[]}>('desk/document-series/read',{snapshotId}).then(d=>{
    // A series numbers one legal entity's documents, so only the statement's own entity's series are offered.
    for(const x of d.series.filter(x=>x.legalEntity?.id===s.legalEntity.id))series.append(new Option(`${x.code} · ${x.prefix}`,x.id));
   },error=>{status.textContent=error instanceof Error?error.message:String(error);});
   form.onsubmit=event=>{event.preventDefault();if(o.busy())return;if(!series.value){status.textContent='Choose a document series.';return;}void review();};
   async function review(){
    const request={context:gasContext(),month:read!.month,legalEntityId:s.legalEntity.id,counterpartyId:s.counterparty.id,agreementCode:s.agreement!.code,
     currency:n.currency,seriesId:series.value};
    const ticket=epoch;status.textContent='Previewing…';draftHost.replaceChildren();
    try{
     const draft=await o.api<Draft>('settlements/documents/preview',request);if(ticket!==epoch||selected!==index)return;
     status.textContent='Review the document. Its number is allocated when it is issued.';
     const evidenceLabel=node('label','Review evidence'),evidence=node('textarea'),issue=node('button','Issue document');
     evidence.dataset.statements='evidence';evidence.required=true;evidence.maxLength=500;issue.type='button';issue.dataset.statements='issue';evidenceLabel.append(evidence);
     draftHost.append(renderCounterpartyDocument(draft.document,null,draft.nextNumber),evidenceLabel,issue);
     issue.onclick=()=>{if(!o.busy())void send(request,draft,evidence.value.trim());};
    }catch(error){if(ticket===epoch)status.textContent=error instanceof Error?error.message:String(error);}
   }
   async function send(request:Record<string,unknown>,draft:Draft,evidence:string){
    if(!evidence){status.textContent='State what was reviewed.';return;}
    const body={preview:request,previewHash:draft.previewHash,contentDigest:draft.contentDigest,expectedPreviousId:draft.document.previousId,evidence};
    // A retry of the same review keeps its operation, so an interrupted issue is answered with its first outcome.
    const key=JSON.stringify(body);if(retained?.key!==key)retained={key,operationId:crypto.randomUUID()};
    status.textContent='Issuing…';
    try{
     const issued=await o.api<{number:string}>('settlements/documents/issue',{...body,operationId:retained.operationId});
     retained=undefined;await load();message.textContent=`Issued ${issued.number}.`;
    }catch(error){status.textContent=error instanceof Error?error.message:String(error);}
   }
  }
 }
 async function load(){
  if(!month.value){message.textContent='Choose a delivery month.';return;}
  const ticket=++epoch;message.textContent='Reading statements…';
  try{
   const value=await o.api<Read>('settlements/statements/read',{context:gasContext(),month:month.value+'-01',legalEntityId:null,counterpartyId:null});
   if(ticket!==epoch)return;read=value;selected=undefined;showList();
  }catch(error){if(ticket===epoch){read=undefined;list.replaceChildren();detail.replaceChildren();message.textContent=error instanceof Error?error.message:String(error);}}
 }
 function forget(){epoch++;read=undefined;selected=undefined;for(const name of [...tables.keys()])clear(name);list.replaceChildren();detail.replaceChildren();message.textContent='';}
 form.onsubmit=event=>{event.preventDefault();if(!o.busy())void load();};
 month.onchange=forget;
 return {
  // A changed header context invalidates what was read; nothing is read again until the person asks.
  reset:forget,
  async load(){if(month.value)await load();},
  sync(){go.disabled=o.busy();month.disabled=o.busy();}
 };
}
