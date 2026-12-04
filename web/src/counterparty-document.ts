// A counterparty document (D523) as the backend states it: a preview, or an issued document with its number. The backend
// assembles, totals and dates every document; this module only lays it out for reading and printing.
export type BillingDetails={id:string;revision:number;effectiveAt:string;addressLines:string[];countryCode:string;invoiceContact:string;taxRegistration:string|null};
export type DocumentParty={id:string;code:string;name:string;revision:number;details:BillingDetails};
export type DocumentLine={tradeId:string;billId:string;billOrdinal:number;direction:string;dueAt:string;dueGroup:string;amount:string};
export type DocumentDueRow={dueGroup:string;receive:string;pay:string;net:string|null};
export type DocumentModel={kind:string;label:string;ordinal:number;previousId:string|null;month:string;documentDate:string;issuedAfterDue:boolean;layoutVersion:string;
 agreement:{id:string;code:string;name:string;revision:number};currency:{catalogId:string;revisionId:string;code:string};
 terms:{id:string;revision:number;effectiveMonth:string;procedure:string;dueGrouping:string;taxTreatment:string};series:{id:string;code:string};
 legalEntity:DocumentParty;counterparty:DocumentParty;lines:DocumentLine[];dueRows:DocumentDueRow[];totals:{receive:string;pay:string;net:string|null};
 notIncluded:{tradeId:string;cashSlot:number;code:string;reason:string}[]};
export type IssuedDocument=DocumentModel&{id:string;number:string;contentDigest:string;evidence:string;effectiveAt:string};

// The backend's own terms in the reader's words. A term this view does not know is shown exactly as the backend named it.
export const documentLabels:Record<string,string>={invoice:'Invoice',credit_note:'Credit note',nil_statement:'Nil statement',net_statement:'Net statement'};
const notIncludedReasons:Record<string,string>={payment_kind:'Charges and cash-outs have no daily determination',stage:'Receipt and fuel stages are not billed',
 rights:'An exercise or swing right governs it',index_convention:'Its index convention is retired'};
const named=(names:Record<string,string>,code:string)=>names[code]??code;
const node=<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string,css?:string)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;if(css)n.className=css;return n;};
const monthName=(value:string)=>new Intl.DateTimeFormat('en',{month:'long',year:'numeric',timeZone:'UTC'}).format(new Date(value+'T00:00:00Z'));
// A due group is a local date, or an exact UTC instant shown as the backend wrote it, to every non-zero fractional digit.
const dueText=(value:string)=>/^\d{4}-\d{2}-\d{2}$/.test(value)?value:value.replace('T',' ').replace(/(?:\.(\d*?)0*)?Z$/,(_,digits?:string)=>digits?`.${digits} UTC`:' UTC');

function table(caption:string,headers:string[],rows:string[][],numeric:number[]){
 // A printed document is a fixed layout, not a record browser, so its sections are plain tables.
 const t=node('table',undefined,'document-table'),head=node('thead'),body=node('tbody'),tr=node('tr');
 t.append(node('caption',caption));
 headers.forEach((h,i)=>{const th=node('th',h);if(numeric.includes(i))th.className='numeric';tr.append(th);});head.append(tr);
 for(const row of rows){const r=node('tr');row.forEach((cell,i)=>{const td=node('td',cell);if(numeric.includes(i))td.className='numeric';r.append(td);});body.append(r);}
 t.append(head,body);return t;
}

function party(title:string,p:DocumentParty){
 const block=node('section',undefined,'document-party');
 block.append(node('h4',title),node('p',p.name,'document-party-name'));
 for(const line of p.details.addressLines)block.append(node('p',line));
 block.append(node('p',p.details.countryCode));
 if(p.details.taxRegistration)block.append(node('p',`Tax registration ${p.details.taxRegistration}`));
 block.append(node('p',`Contact: ${p.details.invoiceContact}`));
 return block;
}

/** Lays out one document. `number` is the issued number, or null for a preview whose number is allocated on issue. */
export function renderCounterpartyDocument(d:DocumentModel,number:string|null,nextNumber?:string){
 const article=node('article',undefined,'counterparty-document');article.dataset.counterpartyDocument=number??'preview';
 const head=node('header',undefined,'document-heading');
 head.append(node('h3',named(documentLabels,d.label)),
  node('p',number?`Number ${number}`:`Preview · number allocated on issue${nextNumber?` (next ${nextNumber})`:''}`,'document-number'),
  node('p',`Document date ${d.documentDate} · delivery month ${monthName(d.month)}`),
  node('p',`Agreement ${d.agreement.name} · ${d.agreement.code} · currency ${d.currency.code.toUpperCase()}`));
 if(d.ordinal>1)head.append(node('p',`Adjustment ${d.ordinal-1} to the month’s earlier documents`,'document-adjustment'));
 if(d.issuedAfterDue)head.append(node('p','Issued after a due date it states','document-late'));
 const parties=node('div',undefined,'document-parties');parties.append(party('From',d.legalEntity),party('To',d.counterparty));
 const net=d.kind==='net_statement';
 article.append(head,parties,
  table('Due',net?['Due','Receive','Pay','Net']:['Due','Receive','Pay'],d.dueRows.map(r=>[dueText(r.dueGroup),r.receive,r.pay,...net?[r.net??'']:[]]),net?[1,2,3]:[1,2]),
  table('Lines',['Trade','Trade document','Direction','Due','Amount'],d.lines.map(l=>[l.tradeId,l.billOrdinal===1?'Monthly bill':`Adjustment note ${l.billOrdinal-1}`,
   l.direction==='receive'?'Receive':l.direction==='pay'?'Pay':l.direction,dueText(l.dueAt),l.amount]),[4]));
 const totals=node('dl',undefined,'document-totals');
 for(const [label,value] of [['Receive',d.totals.receive],['Pay',d.totals.pay],...net?[['Net',d.totals.net??'']]:[]])totals.append(node('dt',label),node('dd',value));
 article.append(totals);
 if(d.notIncluded.length)article.append(table('Payments not included',['Trade','Slot','Payment','Reason'],
  d.notIncluded.map(x=>[x.tradeId,String(x.cashSlot),x.code,named(notIncludedReasons,x.reason)]),[1]));
 article.append(node('p',`Amounts are sums of daily determinations already rounded. Terms revision ${d.terms.revision} · series ${d.series.code} · layout ${d.layoutVersion}.`,'document-footer'));
 return article;
}

/** Prints one document alone: a copy is placed in the print host, and the rest of the page is hidden from the printout. */
export function printCounterpartyDocument(article:HTMLElement){
 const host=document.getElementById('print-document')??document.body.appendChild(Object.assign(document.createElement('div'),{id:'print-document'}));
 host.replaceChildren(article.cloneNode(true));document.body.classList.add('printing-document');
 const done=()=>{document.body.classList.remove('printing-document');host.replaceChildren();window.removeEventListener('afterprint',done);};
 window.addEventListener('afterprint',done);window.print();
}
