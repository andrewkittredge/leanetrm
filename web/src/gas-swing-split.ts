// The split of a swing period a running amendment's effective day cuts (D503). The backend describes the period, names the
// limits each binding states for it and suggests pro rata totals for review; the ticket shows those figures and sends what
// the person enters. It computes none of them.
// periodFrom/periodThrough are the binding's held days of the period, periodStart/periodEnd the period's own; keptCut says
// whether that binding is cut now and states its share, or keeps the share an earlier amendment gave it.
export type SwingCut={periodFrom:string;periodThrough:string;keptDays:number;periodDays:number;periodStart:string;periodEnd:string;
 calendarDays:number;keptCut:boolean;stated:boolean;limitPeriod:string;totalBasis:string|null;
 totalMinimum:string|null;totalMaximum:string|null;changeCount:number|null};
export type SwingShareField='totalMinimum'|'totalMaximum'|'changeCount';
export type SwingShares=Partial<Record<SwingShareField,string>>;
export type SwingSplitRead={cut:SwingCut|null;kept:SwingShareField[];successor:SwingShareField[];
 suggestion:{kept:SwingShares|null;successor:SwingShares|null;belowStep:('kept'|'successor')[];successorWithheld:'other_shape'|'other_days'|null}|null;
 withheld:'period_already_cut'|'stated_share'|null;refusal:{code:string;message:string}|null};
export type SwingSplitEntry={kept:SwingShares;successor:SwingShares};

const labels:Record<SwingShareField,string>={totalMinimum:'Minimum total',totalMaximum:'Maximum total',changeCount:'Changed days'};

/** The split statement the amendment sends: the kept binding's share from the cut period's first day, and the successor's
 * for its first period, each with only the fields entered. */
export function swingSplitTerms(read:SwingSplitRead|null,entry:SwingSplitEntry){
 if(!read?.cut)return {};
 const part=(fields:SwingShareField[],values:SwingShares)=>fields.length?
  Object.fromEntries(fields.flatMap(f=>values[f]?[[f,values[f]]]:[])):undefined;
 return {swingSplit:{periodFrom:read.cut.periodFrom,kept:part(read.kept,entry.kept),successor:part(read.successor,entry.successor)}};
}

/** The suggested totals fill the fields the split shows; the changed-day counts are always typed. The backend suggests no
 * successor share when the successor's right or days do not match the cut period. */
export function suggestedEntry(read:SwingSplitRead,entry:SwingSplitEntry):SwingSplitEntry{
 const fill=(fields:SwingShareField[],values:SwingShares,suggested:SwingShares|null|undefined)=>({...values,
  ...Object.fromEntries(fields.flatMap(f=>f!=='changeCount'&&suggested?.[f]!==undefined?[[f,suggested[f]]]:[]))});
 return {kept:fill(read.kept,entry.kept,read.suggestion?.kept),successor:fill(read.successor,entry.successor,read.suggestion?.successor)};
}

/** The split section, with the refusal the split read names; other refusals are the preview's to show. */
export function renderSwingSplit(host:HTMLElement,read:SwingSplitRead|null,entry:SwingSplitEntry,quantityUnit:string|null,
 on:{edit:(part:'kept'|'successor',field:SwingShareField,value:string)=>void;suggest:()=>void},disabled:boolean){
 const cut=read?.cut;
 host.hidden=!cut&&!read?.refusal;host.replaceChildren();
 if(read?.refusal){
  const note=document.createElement('p');note.className='side-panel-status side-panel-error';note.setAttribute('role','alert');
  note.dataset.role='swing-split-refusal';note.textContent=read.refusal.message;host.append(note);
 }
 if(!cut||!read)return;
 const heading=document.createElement('h3');heading.textContent='Daily quantity limits cut by the effective day';
 const unit=quantityUnit?` ${quantityUnit}`:'';
 const limits=[cut.totalMinimum!==null?`minimum ${cut.totalMinimum}${unit}`:'',cut.totalMaximum!==null?`maximum ${cut.totalMaximum}${unit}`:'',
  cut.changeCount!==null?`${cut.changeCount} changed days`:''].filter(Boolean).join(', ');
 const basis=cut.totalBasis==='per_day_v1'?' per retained day':cut.totalBasis==='per_period_v1'?' for the period':'';
 const summary=document.createElement('p');summary.dataset.role='swing-split-period';
 const held=`${cut.stated?'their stated share':'the limits'} of ${limits}${basis}`;
 summary.textContent=cut.keptCut
  ?`Gas days ${cut.periodStart} to ${cut.periodEnd}: ${cut.keptDays} of ${cut.calendarDays} are kept as booked. The kept terms hold `+
   `${cut.periodFrom} to ${cut.periodThrough} under ${held}. State each binding's own limits for its days.`
  :`Gas days ${cut.periodStart} to ${cut.periodEnd}: earlier terms hold ${cut.periodFrom} to ${cut.periodThrough} under ${held}, `+
   'which stay. State the new terms\' own limits for their first period.';
 host.append(heading,summary);
 const group=(part:'kept'|'successor',fields:SwingShareField[],legend:string)=>{
  if(!fields.length)return;
  const set=document.createElement('fieldset');set.className='ticket-field-group';set.dataset.role='swing-split-'+part;
  const title=document.createElement('legend');title.textContent=legend;set.append(title);
  for(const field of fields){
   const label=document.createElement('label'),input=document.createElement('input');
   label.className='ticket-field ticket-editable';label.dataset.field=field;
   input.className='ticket-control';input.inputMode=field==='changeCount'?'numeric':'decimal';input.value=entry[part][field]??'';input.disabled=disabled;
   input.setAttribute('aria-label',`${legend}: ${labels[field]}`);input.oninput=()=>on.edit(part,field,input.value);
   label.append(field==='changeCount'?labels[field]:labels[field]+unit,input);set.append(label);
  }
  host.append(set);
 };
 group('kept',read.kept,'Kept terms, their days of the period');
 group('successor',read.successor,'New terms, their first period');
 if(read.withheld){
  const note=document.createElement('p');note.className='side-panel-status';note.dataset.role='swing-split-withheld';
  note.textContent=read.withheld==='period_already_cut'
   ?'No totals are suggested: an earlier amendment already divided this period, and its shares stay.'
   :'No totals are suggested: the kept terms hold a stated share or part of the period, which has no pro rata base.';
  host.append(note);
 }
 if(read.suggestion&&(read.suggestion.kept||read.suggestion.successor)){
  const suggest=document.createElement('button');suggest.type='button';suggest.className='secondary';suggest.dataset.role='swing-split-suggest';
  suggest.textContent='Suggest totals pro rata by days';suggest.disabled=disabled;suggest.onclick=on.suggest;
  const note=document.createElement('p');note.className='side-panel-status';
  note.textContent='The suggestion fills the totals for review, the kept share rounded half-even to 18 places and the remainder on the new terms. Changed days are always entered.';
  host.append(suggest,note);
 }
 if(read.suggestion?.successorWithheld&&read.successor.length){
  const note=document.createElement('p');note.className='side-panel-status';note.dataset.role='swing-split-successor-withheld';
  note.textContent=read.suggestion.successorWithheld==='other_shape'
   ?'No totals are suggested for the new terms: their right limits periods another way.'
   :'No totals are suggested for the new terms: their first period is not the rest of this period.';
  host.append(note);
 }
 if(read.suggestion?.belowStep.length){
  const step=document.createElement('p');step.className='side-panel-status';step.dataset.role='swing-split-below-step';
  step.textContent=`No pro rata totals are suggested for ${read.suggestion.belowStep.map(part=>part==='kept'?'the kept terms':'the new terms').join(' or ')}: `+
   'rounded, their minimum and maximum would be less than one planning step apart. Enter those totals.';
  host.append(step);
 }
}
