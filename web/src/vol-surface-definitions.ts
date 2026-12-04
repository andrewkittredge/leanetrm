// D512 (Increment 1): versioned volatility surface definitions and dated absolute default volatility shocks.
// Presentation only: all validation, solver parity, authority and bitemporal resolution live in OpenEtrm.Api and PostgreSQL.
import {emptyGridLayout,renderDataGrid} from './data-grid.js';
import {displayInstant,distinctChoices,friendly,publicText,referenceName} from './market-view.js';
import {zonedField} from './user-time.js';
import {
 type VolSurfaceBindingRevision,
 type VolSurfaceBindingState,
 type VolSurfaceDefinitionSelection,
 type VolSurfaceDefinitionVersion,
 type VolSurfaceProductRef,
 type VolSurfaceShockDefault,
 type VolSurfaceShockDefaultRevision,
 type VolSurfaceShockDefaultState,
 type VolSurfaceShockOwner,
 type VolTransportWingRule,
 parseSurfaceDefinitionValue,
 solverPolicyLabel,
 surfaceDefinitionKey,
 transportWingRuleLabel,
 volModelLabel,
 volShockDefaultInput,
 volShockDefaultText,
 volSurfaceBindingRows,
 volSurfaceDefinitionChoiceLabel,
 volSurfaceDefinitionRows,
 volSurfaceProductKey,
} from './vol-surface-definitions-model.js';

export {
 type VolSurfaceBindingRevision,
 type VolSurfaceBindingState,
 type VolSurfaceDefinitionSelection,
 type VolSurfaceDefinitionVersion,
 type VolSurfaceProductRef,
 type VolSurfaceShockDefault,
 type VolSurfaceShockDefaultRevision,
 type VolSurfaceShockDefaultState,
 type VolSurfaceShockOwner,
 type VolTransportWingRule,
 parseSurfaceDefinitionValue,
 solverPolicyLabel,
 surfaceDefinitionKey,
 transportWingRuleLabel,
 volModelLabel,
 volShockDefaultInput,
 volShockDefaultText,
 volSurfaceBindingRows,
 volSurfaceDefinitionChoiceLabel,
 volSurfaceDefinitionRows,
 volSurfaceProductKey,
};

type Api=<T>(path:string,body?:unknown)=>Promise<T>;

type LibraryResponse={catalogId:string;definitions:VolSurfaceDefinitionVersion[];canEdit:boolean;canPublish:boolean};
type ShockSetupResponse={context:unknown;asOf:string;states:VolSurfaceShockDefaultState[];canEdit:boolean;bases:string[]};
type ShockHistoryResponse={owner:VolSurfaceShockOwner;revisions:VolSurfaceShockDefaultRevision[];hasMore:boolean};
type BindingSetupResponse={context:unknown;asOf:string;states:VolSurfaceBindingState[];canEdit:boolean};
type BindingHistoryResponse={product:VolSurfaceProductRef;revisions:VolSurfaceBindingRevision[];hasMore:boolean};
type ProductRow={catalogId:string;revisionId:string;code:string;name:string;exerciseStyle:string};

function el<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string):HTMLElementTagNameMap[K]{
 const node=document.createElement(tag);if(text!==undefined)node.textContent=publicText(text);return node;
}

/**
 * Surface definitions (Reference Data › Curves › Surface definitions): governed under ReadMarketData, WriteMarketDefinitions
 * and SealMarketDefinitions with no ReadTrades required. Lists all visible definitions and certified per-product valuation
 * surface bindings in shared filterable DataGrids; selecting a row opens its details, publish/record controls and history.
 */
export function setupVolSurfaceDefinitionEditor(o:{
 api:Api;
 run:(work:()=>Promise<void>)=>Promise<void>;
 snapshotId:()=>string;
 zone:()=>string;
 isBusy:()=>boolean;
 authoringUnavailable:()=>string|null;
}){
 const element=el('div');element.className='card vol-surface-definitions-editor';
 const heading=el('h2','Surface definitions');
 const intro=el('p','Versioned volatility surface definitions pin an option product, volatility model, solver policy and optional sticky-moneyness transport wing rule. Publishing requires an explicit absolute or relative default volatility shock; subsequent default shock changes and certified product surface bindings are recorded as dated revisions.');
 intro.className='muted';

 const toolbar=el('div');toolbar.className='schedule-actions';
 const fresh=el('button','New surface definition');fresh.type='button';fresh.id='vol-surface-def-new';fresh.className='secondary';
 const reloadBtn=el('button','Reload');reloadBtn.type='button';reloadBtn.id='vol-surface-def-reload';reloadBtn.className='secondary';
 toolbar.append(fresh,reloadBtn);

 const listHost=el('div');listHost.id='vol-surface-def-list';listHost.className='vol-surface-def-grid';
 const emptyNote=el('p','No volatility surface definitions are visible at this context.');emptyNote.className='muted';emptyNote.id='vol-surface-def-empty';emptyNote.hidden=true;

 const detail=el('section');detail.className='vol-surface-def-detail';detail.id='vol-surface-def-detail';detail.hidden=true;
 const detailTitle=el('h3');detailTitle.id='vol-surface-def-title';
 const detailMeta=el('p');detailMeta.className='field-help';detailMeta.id='vol-surface-def-meta';

 const form=el('form');form.id='vol-surface-def-form';form.noValidate=true;
 const codeInput=el('input');codeInput.id='vol-surface-def-code';codeInput.maxLength=64;codeInput.placeholder='e.g. nymex_on_default';codeInput.autocomplete='off';
 const nameInput=el('input');nameInput.id='vol-surface-def-name';nameInput.maxLength=80;nameInput.placeholder='Readable definition name';nameInput.autocomplete='off';
 const productSelect=el('select');productSelect.id='vol-surface-def-product';
 const productHint=el('p');productHint.className='field-help';productHint.id='vol-surface-def-product-hint';
 const modelSelect=el('select');modelSelect.id='vol-surface-def-model';
 modelSelect.append(new Option('Choose volatility model…',''),new Option(volModelLabel('smile_quadratic_log_moneyness_v1'),'smile_quadratic_log_moneyness_v1'));
 const solverSelect=el('select');solverSelect.id='vol-surface-def-solver';
 solverSelect.append(
  new Option('Choose solver policy…',''),
  new Option(solverPolicyLabel('american_futures_option_crr_v1'),'american_futures_option_crr_v1'),
  new Option(solverPolicyLabel('european_futures_option_black76_v1'),'european_futures_option_black76_v1'),
 );
 const wingRuleSelect=el('select');wingRuleSelect.id='vol-surface-def-wing-rule';
 wingRuleSelect.append(
  new Option(transportWingRuleLabel(null),''),
  new Option(transportWingRuleLabel('model_continuation_v1'),'model_continuation_v1'),
  new Option(transportWingRuleLabel('refuse'),'refuse'),
 );
 const wingRuleHint=el('p','Optional: leave blank if this surface is used for sticky strike only. Sticky-moneyness dynamics requires an explicit wing rule.');
 wingRuleHint.className='field-help';wingRuleHint.id='vol-surface-def-wing-rule-hint';

 const fieldRow=(caption:string,control:HTMLElement,help?:HTMLElement)=>{
  const row=el('div'),label=el('label',caption);label.htmlFor=control.id;row.append(label,control);if(help)row.append(help);return row;
 };
 const termsFieldset=el('fieldset');termsFieldset.className='curve-definition-section';
 termsFieldset.append(
  el('legend','Definition terms'),
  fieldRow('Code',codeInput),
  fieldRow('Name',nameInput),
  fieldRow('Option product',productSelect,productHint),
  fieldRow('Volatility model',modelSelect),
  fieldRow('Solver policy',solverSelect),
  fieldRow('Transport wing rule',wingRuleSelect,wingRuleHint),
 );

 const basisSelect=(id:string)=>{
  const s=el('select');s.id=id;
  s.append(
   new Option('Choose shock basis…',''),
   new Option('Absolute (annualized vol points)','absolute'),
   new Option('Relative (% of volatility)','relative'),
  );
  return s;
 };
 const syncShockBasisCopy=(basis:string,input:HTMLInputElement,help:HTMLElement,prefix:string)=>{
  if(basis==='relative'){
   input.placeholder='e.g. 0.05 (5.00% of volatility)';
   help.textContent=`${prefix}positive relative fraction below 0.5 with an exact half step (0.05 = 5.00% of volatility).`;
  }else if(basis==='absolute'){
   input.placeholder='e.g. 0.01 (1.00 vol pt)';
   help.textContent=`${prefix}positive annualized volatility amount below 1 with an exact half step (0.01 = 1.00 vol pt).`;
  }else{
   input.placeholder='Choose a basis, then enter amount';
   help.textContent=`${prefix}choose absolute vol points (below 1) or relative fraction (below 0.5) with an exact half step.`;
  }
 };

 // Atomic publish requires an explicit absolute or relative initial default volatility shock (never pre-filled on a new definition).
 const publishBox=el('fieldset');publishBox.className='curve-definition-section';publishBox.id='vol-surface-def-publish-box';publishBox.hidden=true;
 const publishBasis=basisSelect('vol-surface-def-publish-basis');
 const publishShock=el('input');publishShock.id='vol-surface-def-publish-shock';publishShock.type='text';publishShock.inputMode='decimal';publishShock.maxLength=45;publishShock.autocomplete='off';
 const publishHelp=el('p');publishHelp.className='field-help';
 syncShockBasisCopy('',publishShock,publishHelp,'Required on publish: ');
 publishBasis.onchange=()=>syncShockBasisCopy(publishBasis.value,publishShock,publishHelp,'Required on publish: ');
 publishBox.append(
  el('legend','Initial default volatility shock (required to publish)'),
  fieldRow('Shock basis',publishBasis),
  fieldRow('Volatility shock amount',publishShock,publishHelp),
 );

 const actions=el('div');actions.className='schedule-actions';
 const saveBtn=el('button','Save draft');saveBtn.type='button';saveBtn.id='vol-surface-def-save';saveBtn.className='secondary';
 const publishBtn=el('button','Publish version');publishBtn.type='button';publishBtn.id='vol-surface-def-publish';publishBtn.hidden=true;
 const status=el('p');status.id='vol-surface-def-status';status.className='field-help';status.setAttribute('role','status');
 const errorNote=el('p');errorNote.id='vol-surface-def-error';errorNote.className='field-error';errorNote.hidden=true;
 actions.append(saveBtn,publishBtn);
 form.append(termsFieldset,publishBox,actions,status,errorNote);

 // Dated default volatility shock panel (shown for published versions).
 const shockSection=el('section');shockSection.className='shock-default-panel';shockSection.id='vol-surface-def-shock-panel';shockSection.hidden=true;
 const shockHeading=el('h4','Default volatility shock');
 const shockStatus=el('p');shockStatus.className='field-help';shockStatus.id='vol-surface-shock-status';shockStatus.setAttribute('role','status');
 const shockHistoryHost=el('div');shockHistoryHost.id='vol-surface-def-shock-history';
 const shockMore=el('p');shockMore.className='field-help';shockMore.hidden=true;
 const shockForm=el('form');shockForm.id='vol-surface-shock-form';shockForm.noValidate=true;shockForm.hidden=true;
 const shockBasis=basisSelect('vol-surface-shock-basis');
 const shockAmount=el('input');shockAmount.id='vol-surface-shock-amount';shockAmount.type='text';shockAmount.inputMode='decimal';shockAmount.maxLength=45;shockAmount.autocomplete='off';
 const shockHelp=el('p');shockHelp.className='field-help';
 syncShockBasisCopy('',shockAmount,shockHelp,'Explicit shock: ');
 shockBasis.onchange=()=>syncShockBasisCopy(shockBasis.value,shockAmount,shockHelp,'Explicit shock: ');
 const shockFromStart=el('input');shockFromStart.id='vol-surface-shock-from-start';shockFromStart.type='checkbox';
 const shockEffective=el('input');shockEffective.id='vol-surface-shock-effective';
 const shockEffectiveRow=fieldRow('Effective',shockEffective);
 const shockInstant=zonedField(shockEffective,o.zone,o.api);
 const shockReason=el('input');shockReason.id='vol-surface-shock-reason';shockReason.type='text';shockReason.maxLength=500;shockReason.placeholder='Reason for default volatility shock change';
 const shockRecordBtn=el('button','Record shock default revision');shockRecordBtn.type='submit';shockRecordBtn.id='vol-surface-shock-record';
 const shockError=el('p');shockError.className='field-error';shockError.id='vol-surface-shock-error';shockError.hidden=true;
 const startLabel=el('label');startLabel.append(shockFromStart,' From the definition\'s start');
 shockForm.append(
  fieldRow('Shock basis',shockBasis),
  fieldRow('Volatility shock amount',shockAmount,shockHelp),
  startLabel,
  shockEffectiveRow,
  fieldRow('Reason',shockReason),
  shockRecordBtn,
  shockError,
 );
 shockFromStart.onchange=()=>{shockEffectiveRow.hidden=shockFromStart.checked;};
 shockSection.append(shockHeading,shockStatus,shockHistoryHost,shockMore,shockForm);

 detail.append(detailTitle,detailMeta,form,shockSection);

 // D512 Increment 2 (D514): certified per-product valuation surface bindings (ReadMarketData / SealMarketDefinitions, no ReadTrades).
 const bindingsSection=el('section');bindingsSection.className='vol-surface-def-detail';bindingsSection.id='vol-surface-bindings-section';
 const bindingsHeading=el('h3','Product bindings');
 const bindingsIntro=el('p','Certified per-product bindings choose which published volatility surface definition supplies anchor volatilities when Risk explicitly opts into surface-backed option valuation. Unbound products are never assigned a default.');
 bindingsIntro.className='muted';
 const bindingsListHost=el('div');bindingsListHost.id='vol-surface-binding-list';bindingsListHost.className='vol-surface-def-grid';
 const bindingsEmpty=el('p','No listed futures option products are visible at this context.');bindingsEmpty.className='muted';bindingsEmpty.id='vol-surface-binding-empty';bindingsEmpty.hidden=true;
 const bindingsTruncated=el('p','Showing the first 10 pages of listed option products; additional products are not shown.');bindingsTruncated.className='field-help';bindingsTruncated.id='vol-surface-binding-truncated';bindingsTruncated.hidden=true;

 const bindingDetail=el('section');bindingDetail.className='shock-default-panel';bindingDetail.id='vol-surface-binding-detail';bindingDetail.hidden=true;
 const bindingTitle=el('h4');bindingTitle.id='vol-surface-binding-title';
 const bindingStatus=el('p');bindingStatus.className='field-help';bindingStatus.id='vol-surface-binding-status';bindingStatus.setAttribute('role','status');
 const bindingHistoryHost=el('div');bindingHistoryHost.id='vol-surface-binding-history';
 const bindingMore=el('p');bindingMore.className='field-help';bindingMore.hidden=true;
 const bindingForm=el('form');bindingForm.id='vol-surface-binding-form';bindingForm.noValidate=true;bindingForm.hidden=true;
 const bindingDefSelect=el('select');bindingDefSelect.id='vol-surface-binding-definition';
 const bindingFromStart=el('input');bindingFromStart.id='vol-surface-binding-from-start';bindingFromStart.type='checkbox';
 const bindingEffective=el('input');bindingEffective.id='vol-surface-binding-effective';
 const bindingEffectiveRow=fieldRow('Effective',bindingEffective);
 const bindingInstant=zonedField(bindingEffective,o.zone,o.api);
 const bindingReason=el('input');bindingReason.id='vol-surface-binding-reason';bindingReason.type='text';bindingReason.maxLength=500;bindingReason.placeholder='Reason for binding this surface definition';
 const bindingRecordBtn=el('button','Record product binding revision');bindingRecordBtn.type='submit';bindingRecordBtn.id='vol-surface-binding-record';
 const bindingError=el('p');bindingError.className='field-error';bindingError.id='vol-surface-binding-error';bindingError.hidden=true;
 const bindingStartLabel=el('label');bindingStartLabel.append(bindingFromStart,' From the product\'s start');
 bindingForm.append(
  fieldRow('Published surface definition',bindingDefSelect),
  bindingStartLabel,
  bindingEffectiveRow,
  fieldRow('Reason',bindingReason),
  bindingRecordBtn,
  bindingError,
 );
 bindingFromStart.onchange=()=>{bindingEffectiveRow.hidden=bindingFromStart.checked;};
 bindingDetail.append(bindingTitle,bindingStatus,bindingHistoryHost,bindingMore,bindingForm);
 bindingsSection.append(bindingsHeading,bindingsIntro,bindingsListHost,bindingsEmpty,bindingsTruncated,bindingDetail);

 element.append(heading,intro,toolbar,listHost,emptyNote,detail,bindingsSection);

 let library:LibraryResponse={catalogId:'',definitions:[],canEdit:false,canPublish:false};
 let products:ProductRow[]=[];
 let productsTruncated=false;
 let statesByKey=new Map<string,VolSurfaceShockDefaultState>();
 let shockSetup:ShockSetupResponse|undefined;
 let bindingStatesByKey=new Map<string,VolSurfaceBindingState>();
 let bindingSetup:BindingSetupResponse|undefined;
 let opened:VolSurfaceDefinitionVersion|undefined;
 let openedHistory:ShockHistoryResponse|undefined;
 let openedBindingProduct:VolSurfaceProductRef|undefined;
 let openedBindingHistory:BindingHistoryResponse|undefined;
 let creating=false;
 let loaded=false;
 let loadSeq=0;
 let openSeq=0;
 let bindingSeq=0;
 let gridLayout=emptyGridLayout();
 let historyLayout=emptyGridLayout();
 let bindingGridLayout=emptyGridLayout();
 let bindingHistoryLayout=emptyGridLayout();
 let pendingSave:{body:string;requestId:string}|undefined;
 let pendingPublish:{body:string;requestId:string}|undefined;
 let pendingShock:{body:string;requestId:string}|undefined;
 let pendingBinding:{body:string;requestId:string}|undefined;

 function clearMessages(){
  errorNote.hidden=true;errorNote.textContent='';status.textContent='';
  shockError.hidden=true;shockError.textContent='';
  bindingError.hidden=true;bindingError.textContent='';
 }

 function syncProductHint(){
  const selected=products.find(p=>`${p.catalogId}|${p.revisionId}|${p.code}`===productSelect.value);
  if(!selected){productHint.textContent='';return;}
  if(selected.exerciseStyle==='american'){
   productHint.textContent=`Exercise style: American · requires ${solverPolicyLabel('american_futures_option_crr_v1')}.`;
  }else if(selected.exerciseStyle==='european'){
   productHint.textContent=`Exercise style: European · requires ${solverPolicyLabel('european_futures_option_black76_v1')}.`;
  }else{
   productHint.textContent='Exercise style is missing or unsupported for this option product.';
  }
 }
 productSelect.onchange=syncProductHint;

 function renderProductOptions(keepValue?:string){
  const items=distinctChoices(products.map(p=>({
   value:`${p.catalogId}|${p.revisionId}|${p.code}`,
   label:p.exerciseStyle?`${referenceName(p.name,p.code)} (${friendly(p.exerciseStyle)})`:referenceName(p.name,p.code),
  })));
  productSelect.replaceChildren(new Option('Choose listed option product…',''),...items.map(i=>new Option(i.label,i.value)));
  if(keepValue&&items.some(i=>i.value===keepValue))productSelect.value=keepValue;
  else if(keepValue&&opened){
   const label=`${referenceName(opened.product.name??opened.product.code,opened.product.code)}`;
   productSelect.append(new Option(label,keepValue));
   productSelect.value=keepValue;
  }
  syncProductHint();
 }

 function renderGrid(){
  listHost.replaceChildren();
  emptyNote.hidden=library.definitions.length>0;
  if(!library.definitions.length)return;
  const rows=volSurfaceDefinitionRows(library.definitions,statesByKey);
  renderDataGrid(listHost,'vol-surface-definitions','catalog',
   ['Name','Code','Product','Model','Solver policy','Transport wing rule','State','Version','Active default shock'],
   rows,[7],o.isBusy,
   {
    keys:['name','code','product','model','solver','wingRule','state','version','shock'],
    rowKeys:library.definitions.map(d=>surfaceDefinitionKey(d.id,d.version)),
    layout:gridLayout,
    onLayout(next){gridLayout=next;},
    onRowOpen(index){void o.run(()=>openDefinition(library.definitions[index]));},
    pageSize:25,
   });
 }

 function renderShockHistory(def:VolSurfaceDefinitionVersion,history:ShockHistoryResponse){
  shockHistoryHost.replaceChildren();
  if(history.revisions.length){
   renderDataGrid(shockHistoryHost,'vol-surface-shock-history',surfaceDefinitionKey(def.id,def.version),
    ['Revision','Default shock','Effective','Known','Reason'],
    history.revisions.map(r=>[
     String(r.revision),
     volShockDefaultText(r.default),
     r.effectiveAt?displayInstant(r.effectiveAt,o.zone()):'From the definition\'s start',
     displayInstant(r.knownAt,o.zone()),
     publicText(r.reason),
    ]),
    [0],o.isBusy,
    {keys:['revision','default','effective','known','reason'],rowKeys:history.revisions.map(r=>r.id),layout:historyLayout,onLayout(next){historyLayout=next;},pageSize:25});
  }
  shockMore.textContent=history.hasMore?'Older revisions are not shown.':'';
  shockMore.hidden=!history.hasMore;
 }

 function detailMetaText(def:VolSurfaceDefinitionVersion):string{
  if(def.state==='published'){
   const known=def.knownFrom?` · known from ${displayInstant(def.knownFrom,o.zone())}`:' · pending knowledge certification';
   return `Published${known}. Published versions are immutable; saving an edit starts a new draft version for the same product.`;
  }
  return `Draft · generation ${def.generation}.`;
 }

 async function loadShockHistory(def:VolSurfaceDefinitionVersion,seq:number){
  shockSection.hidden=false;
  shockHistoryHost.replaceChildren();
  shockMore.hidden=true;
  shockError.hidden=true;
  openedHistory=undefined;
  const owner:VolSurfaceShockOwner={catalogId:library.catalogId,definitionId:def.id,version:def.version};
  const state=statesByKey.get(surfaceDefinitionKey(def.id,def.version));
  if(!shockSetup){
   shockStatus.textContent='Choose an As of date above to inspect and manage dated default volatility shocks.';
   shockForm.hidden=true;sync();return;
  }
  shockStatus.textContent=state?.selected
   ?`In force at this close: ${volShockDefaultText(state.selected.default)} (revision ${state.selected.revision}).`
   :state?.headRevision?'No revision is in force at this close: known revisions take effect later.'
   :'No active default volatility shock at this close.';
  const history=await o.api<ShockHistoryResponse>('vol-surface-shock-defaults/history',
   {context:shockSetup.context,asOf:shockSetup.asOf,owner,offset:0,limit:25});
  if(seq!==openSeq)return;
  openedHistory=history;
  renderShockHistory(def,history);
  const head=history.revisions[0];
  headHasEffectiveAt=!!head?.effectiveAt;
  shockFromStart.checked=false;
  shockEffectiveRow.hidden=false;
  shockBasis.value='';
  shockAmount.value='';
  syncShockBasisCopy('',shockAmount,shockHelp,'Explicit shock: ');
  shockReason.value='';
  const unavailable=o.authoringUnavailable();
  shockForm.hidden=!shockSetup.canEdit||!!unavailable;
  sync();
 }

 async function openDefinition(def:VolSurfaceDefinitionVersion){
  const seq=++openSeq;
  creating=false;opened=def;openedHistory=undefined;clearMessages();
  pendingSave=undefined;pendingPublish=undefined;pendingShock=undefined;
  detail.hidden=false;
  detailTitle.textContent=`${publicText(def.name)} · Version ${def.version} (${friendly(def.state)})`;
  detailMeta.textContent=detailMetaText(def);
  codeInput.value=def.code;
  nameInput.value=def.name;
  const productVal=`${def.product.referenceCatalogId}|${def.product.referenceRevisionId}|${def.product.code}`;
  renderProductOptions(productVal);
  modelSelect.value=def.model;
  solverSelect.value=def.solverPolicy;
  wingRuleSelect.value=def.transportWingRule??'';

  const unavailable=o.authoringUnavailable();
  const canAuthor=library.canEdit&&!unavailable;
  const canSeal=library.canPublish&&!unavailable;
  const hasDraftForDef=library.definitions.some(d=>d.id===def.id&&d.state==='draft');
  const editable=canAuthor&&(def.state==='draft'||!hasDraftForDef);

  headHasEffectiveAt=false;
  renderDetailControls(editable,true,def.state==='published'||!editable);
  saveBtn.hidden=!editable;
  saveBtn.textContent=def.state==='published'?'Start new draft version':'Save draft';

  const publishable=def.state==='draft'&&canSeal;
  publishBox.hidden=!publishable;
  publishBtn.hidden=!publishable;
  publishBasis.value='';
  publishShock.value='';
  syncShockBasisCopy('',publishShock,publishHelp,'Required on publish: ');

  if(def.state==='published'){
   await loadShockHistory(def,seq);
  }else{
   shockSection.hidden=true;
  }
 }

 function startNew(){
  const unavailable=o.authoringUnavailable();
  if(!library.canEdit||unavailable){
   errorNote.textContent=unavailable??'Saving surface definitions requires Write market definitions.';
   errorNote.hidden=false;return;
  }
  ++openSeq;
  creating=true;opened=undefined;openedHistory=undefined;clearMessages();
  pendingSave=undefined;pendingPublish=undefined;pendingShock=undefined;
  detail.hidden=false;
  detailTitle.textContent='New volatility surface definition (draft)';
  detailMeta.textContent='Choose an exact listed option product, volatility model, matching solver policy and optional transport wing rule. Nothing is pre-filled.';
  codeInput.value='';
  nameInput.value='';
  renderProductOptions('');
  modelSelect.value='';
  solverSelect.value='';
  wingRuleSelect.value='';
  headHasEffectiveAt=false;
  renderDetailControls(true,false,false);
  saveBtn.hidden=false;saveBtn.textContent='Save draft';
  publishBox.hidden=true;publishBtn.hidden=true;publishBasis.value='';publishShock.value='';
  syncShockBasisCopy('',publishShock,publishHelp,'Required on publish: ');
  shockSection.hidden=true;
 }

 fresh.onclick=startNew;
 reloadBtn.onclick=()=>void o.run(()=>load());

 saveBtn.onclick=()=>void o.run(async()=>{
  clearMessages();
  const unavailable=o.authoringUnavailable();
  if(unavailable)throw Error(unavailable);
  const code=codeInput.value.trim(),name=nameInput.value.trim();
  const prodParts=productSelect.value.split('|');
  const model=modelSelect.value,solverPolicy=solverSelect.value;
  const wingRule=wingRuleSelect.value;
  if(!code||!name||prodParts.length!==3||!model||!solverPolicy){
   errorNote.textContent='Complete code, name, option product, volatility model and solver policy before saving.';
   errorNote.hidden=false;return;
  }
  const body={
   definition:{code,name,product:{referenceCatalogId:prodParts[0],referenceRevisionId:prodParts[1],code:prodParts[2]},model,solverPolicy,
    ...(wingRule?{transportWingRule:wingRule as VolTransportWingRule}:{})},
   id:opened?.id??null,version:opened?.version??null,generation:opened?.generation??null,expectedState:opened?.state??null,
  };
  const key=JSON.stringify(body);
  if(pendingSave?.body!==key)pendingSave={body:key,requestId:crypto.randomUUID()};
  try{
   const receipt=await o.api<{id:string;version:number;generation:number;state:string}>('vol-surface-definitions/save',{requestId:pendingSave.requestId,...body});
   pendingSave=undefined;
   await load({id:receipt.id,version:receipt.version});
   status.textContent=`Saved draft version ${receipt.version} (generation ${receipt.generation}).`;
  }catch(cause){
   errorNote.textContent=cause instanceof Error?cause.message:String(cause);errorNote.hidden=false;
  }
 });

 publishBtn.onclick=()=>void o.run(async()=>{
  clearMessages();
  if(!opened||opened.state!=='draft')return;
  const unavailable=o.authoringUnavailable();
  if(unavailable)throw Error(unavailable);
  let shockDefault:VolSurfaceShockDefault;
  try{shockDefault=volShockDefaultInput(publishShock.value,publishBasis.value);}
  catch(cause){errorNote.textContent=cause instanceof Error?cause.message:String(cause);errorNote.hidden=false;return;}
  const body={id:opened.id,version:opened.version,generation:opened.generation,shockDefault};
  const key=JSON.stringify(body);
  if(pendingPublish?.body!==key)pendingPublish={body:key,requestId:crypto.randomUUID()};
  try{
   const receipt=await o.api<{id:string;version:number}>('vol-surface-definitions/publish',{requestId:pendingPublish.requestId,...body});
   pendingPublish=undefined;
   await load({id:receipt.id,version:receipt.version});
   status.textContent=`Published version ${receipt.version} with initial default shock ${volShockDefaultText(shockDefault)}.`;
  }catch(cause){
   errorNote.textContent=cause instanceof Error?cause.message:String(cause);errorNote.hidden=false;
  }
 });

 shockForm.onsubmit=event=>{event.preventDefault();void o.run(async()=>{
  shockError.hidden=true;shockError.textContent='';
  if(!opened||opened.state!=='published'||!shockSetup)return;
  const unavailable=o.authoringUnavailable();
  if(unavailable){shockError.textContent=unavailable;shockError.hidden=false;return;}
  try{
   const stated=volShockDefaultInput(shockAmount.value,shockBasis.value);
   const reason=shockReason.value.trim();
   if(!reason)throw Error('State why this default volatility shock revision applies.');
   const effectiveAt=shockFromStart.checked?null:shockEffective.value?await shockInstant.instant()
    :(()=>{throw Error('Choose when the default volatility shock takes effect, or select From the definition\'s start.');})();
   const state=statesByKey.get(surfaceDefinitionKey(opened.id,opened.version));
   const owner:VolSurfaceShockOwner={catalogId:library.catalogId,definitionId:opened.id,version:opened.version};
   const command={owner,expectedRevision:state?.headRevision??0,default:stated,effectiveAt,reason};
   const key=JSON.stringify(command);
   if(pendingShock?.body!==key)pendingShock={body:key,requestId:crypto.randomUUID()};
   await o.api('vol-surface-shock-defaults/record',{context:shockSetup.context,asOf:shockSetup.asOf,command:{...command,requestId:pendingShock.requestId}});
   pendingShock=undefined;
   await load({id:opened.id,version:opened.version});
   status.textContent=`Recorded default volatility shock revision ${volShockDefaultText(stated)}.`;
  }catch(cause){
   shockError.textContent=cause instanceof Error?cause.message:String(cause);shockError.hidden=false;
  }
 });};

 function productRefs():VolSurfaceProductRef[]{
  return products.map(p=>({referenceCatalogId:p.catalogId,referenceRevisionId:p.revisionId,code:p.code,name:p.name,exerciseStyle:p.exerciseStyle}));
 }

 function renderBindingsGrid(){
  bindingsListHost.replaceChildren();
  const refs=productRefs();
  bindingsEmpty.hidden=refs.length>0;
  bindingsTruncated.hidden=!productsTruncated;
  if(!refs.length)return;
  const rows=volSurfaceBindingRows(refs,bindingStatesByKey,iso=>displayInstant(iso,o.zone()),!!bindingSetup);
  renderDataGrid(bindingsListHost,'vol-surface-bindings','products',
   ['Product','Code','Exercise style','Status','Bound definition','Revision','Effective'],
   rows,[5],o.isBusy,
   {
    keys:['product','code','exerciseStyle','status','definition','revision','effective'],
    rowKeys:refs.map(p=>volSurfaceProductKey(p)),
    layout:bindingGridLayout,
    onLayout(next){bindingGridLayout=next;},
    onRowOpen(index){void o.run(()=>openBinding(refs[index]));},
    pageSize:25,
   });
 }

 function renderBindingHistory(product:VolSurfaceProductRef,history:BindingHistoryResponse){
  bindingHistoryHost.replaceChildren();
  if(history.revisions.length){
   renderDataGrid(bindingHistoryHost,'vol-surface-binding-history',volSurfaceProductKey(product),
    ['Revision','Bound definition','Model','Solver policy','Effective','Known','Reason'],
    history.revisions.map(r=>[
     String(r.revision),
     `${publicText(referenceName(r.definition.name,r.definition.code))} · v${r.definition.version}`,
     volModelLabel(r.definition.model),
     solverPolicyLabel(r.definition.solverPolicy),
     r.effectiveAt?displayInstant(r.effectiveAt,o.zone()):'From the product\'s start',
     displayInstant(r.knownAt,o.zone()),
     publicText(r.reason),
    ]),
    [0],o.isBusy,
    {
     keys:['revision','definition','model','solver','effective','known','reason'],
     rowKeys:history.revisions.map(r=>r.id),
     layout:bindingHistoryLayout,
     onLayout(next){bindingHistoryLayout=next;},
     pageSize:25,
    });
  }
  bindingMore.textContent=history.hasMore?'Older revisions are not shown.':'';
  bindingMore.hidden=!history.hasMore;
 }

 function renderBindingDefinitionChoices(product:VolSurfaceProductRef){
  const key=volSurfaceProductKey(product);
  const candidates=library.definitions.filter(d=>d.state==='published'&&volSurfaceProductKey(d.product)===key);
  const choices=distinctChoices(candidates.map(d=>({
   value:surfaceDefinitionKey(d.id,d.version),
   label:`${referenceName(d.name,d.code)} · v${d.version} (${solverPolicyLabel(d.solverPolicy)})`,
  })));
  bindingDefSelect.replaceChildren(
   new Option(choices.length?'Choose published surface definition…':'No published surface definitions for this product',''),
   ...choices.map(c=>new Option(c.label,c.value)),
  );
  bindingDefSelect.value='';
 }

 async function openBinding(product:VolSurfaceProductRef){
  const seq=++bindingSeq;
  openedBindingProduct=product;
  openedBindingHistory=undefined;
  pendingBinding=undefined;
  bindingError.hidden=true;bindingError.textContent='';
  bindingEffective.value='';
  bindingReason.value='';
  bindingFromStart.checked=false;
  bindingEffectiveRow.hidden=false;
  bindingHeadHasEffectiveAt=false;
  bindingForm.hidden=true;
  bindingDetail.hidden=false;
  bindingTitle.textContent=`${publicText(referenceName(product.name??product.code,product.code))} (${publicText(product.code)})`;
  bindingHistoryHost.replaceChildren();
  bindingMore.hidden=true;
  renderBindingDefinitionChoices(product);
  const state=bindingStatesByKey.get(volSurfaceProductKey(product));
  if(!bindingSetup){
   bindingStatus.textContent='Choose an As of date above to inspect and manage certified product surface bindings.';
   sync();return;
  }
  bindingStatus.textContent=state?.selected
   ?`In force at this close: ${publicText(referenceName(state.selected.definition.name,state.selected.definition.code))} · v${state.selected.definition.version} (revision ${state.selected.revision}).`
   :state?.headRevision?'No binding revision is in force at this close: known revisions take effect later.'
   :'Unbound at this close: opt-in surface-backed valuation will refuse this product until a published surface definition is bound.';
  sync();
  const exactProduct:VolSurfaceProductRef={referenceCatalogId:product.referenceCatalogId,referenceRevisionId:product.referenceRevisionId,code:product.code};
  const history=await o.api<BindingHistoryResponse>('vol-surface-bindings/history',
   {context:bindingSetup.context,asOf:bindingSetup.asOf,product:exactProduct,offset:0,limit:25});
  if(seq!==bindingSeq)return;
  openedBindingHistory=history;
  renderBindingHistory(product,history);
  bindingHeadHasEffectiveAt=!!history.revisions[0]?.effectiveAt;
  bindingFromStart.checked=false;
  bindingEffectiveRow.hidden=false;
  bindingEffective.value='';
  bindingReason.value='';
  const unavailable=o.authoringUnavailable();
  bindingForm.hidden=!bindingSetup.canEdit||!!unavailable;
  sync();
 }

 bindingForm.onsubmit=event=>{event.preventDefault();void o.run(async()=>{
  bindingError.hidden=true;bindingError.textContent='';
  if(!openedBindingProduct||!bindingSetup)return;
  const unavailable=o.authoringUnavailable();
  if(unavailable){bindingError.textContent=unavailable;bindingError.hidden=false;return;}
  try{
   const definition=parseSurfaceDefinitionValue(bindingDefSelect.value);
   if(!definition)throw Error('Choose a published surface definition for this option product.');
   const reason=bindingReason.value.trim();
   if(!reason)throw Error('State why this product surface binding revision applies.');
   const effectiveAt=bindingFromStart.checked?null:bindingEffective.value?await bindingInstant.instant()
    :(()=>{throw Error('Choose when this binding takes effect, or select From the product\'s start.');})();
   const state=bindingStatesByKey.get(volSurfaceProductKey(openedBindingProduct));
   const product:VolSurfaceProductRef={
    referenceCatalogId:openedBindingProduct.referenceCatalogId,
    referenceRevisionId:openedBindingProduct.referenceRevisionId,
    code:openedBindingProduct.code,
   };
   const command={product,expectedRevision:state?.headRevision??0,definition,effectiveAt,reason};
   const key=JSON.stringify(command);
   if(pendingBinding?.body!==key)pendingBinding={body:key,requestId:crypto.randomUUID()};
   await o.api('vol-surface-bindings/record',{
    context:bindingSetup.context,asOf:bindingSetup.asOf,
    command:{...command,requestId:pendingBinding.requestId},
   });
   pendingBinding=undefined;
   const targetProduct=openedBindingProduct;
   await load(undefined,targetProduct);
   bindingStatus.textContent=`Recorded product binding revision for ${publicText(targetProduct.code)}.`;
  }catch(cause){
   bindingError.textContent=cause instanceof Error?cause.message:String(cause);bindingError.hidden=false;
  }
 });};

 async function loadProducts(seq:number):Promise<{rows:ProductRow[];truncated:boolean}|null>{
  const snap=o.snapshotId();
  const collected:ProductRow[]=[];
  let offset=0;
  let truncated=false;
  for(let pageIndex=0;pageIndex<10;pageIndex++){
   const params=new URLSearchParams({table:'futures_option_products',offset:String(offset)});
   if(snap)params.set('snapshotId',snap);
   const page=await o.api<{referenceRevision?:{catalogId:string;revisionId:string};rows:Record<string,unknown>[];offset:number;pageSize:number;hasMore:boolean}>('reference/catalog?'+params);
   if(seq!==loadSeq)return null;
   for(const r of page.rows){
    const catalogId=String(r.catalog_id??page.referenceRevision?.catalogId??'');
    const revisionId=String(r.revision_id??page.referenceRevision?.revisionId??'');
    if(!catalogId||!revisionId)continue;
    collected.push({catalogId,revisionId,code:String(r.code),name:String(r.name??r.code),exerciseStyle:typeof r.exercise_style==='string'?r.exercise_style:''});
   }
   if(!page.hasMore)break;
   if(pageIndex===9){truncated=true;break;}
   offset=page.offset+page.pageSize;
  }
  return {rows:collected,truncated};
 }

 async function load(selectTarget?:VolSurfaceDefinitionSelection,selectBindingProduct?:VolSurfaceProductRef){
  const seq=++loadSeq;
  clearMessages();
  const nextLibrary=await o.api<LibraryResponse>('vol-surface-definitions');
  if(seq!==loadSeq)return;
  const loadedProducts=await loadProducts(seq);
  if(!loadedProducts||seq!==loadSeq)return;
  const published=nextLibrary.definitions.filter(d=>d.state==='published');
  const nextStatesByKey=new Map<string,VolSurfaceShockDefaultState>();
  let nextShockSetup:ShockSetupResponse|undefined;
  const nextBindingStatesByKey=new Map<string,VolSurfaceBindingState>();
  let nextBindingSetup:BindingSetupResponse|undefined;
  const snap=o.snapshotId();
  if(snap&&published.length){
   const owners:VolSurfaceShockOwner[]=published.map(d=>({catalogId:nextLibrary.catalogId,definitionId:d.id,version:d.version}));
   nextShockSetup=await o.api<ShockSetupResponse>('vol-surface-shock-defaults/setup',{snapshotId:snap,owners});
   if(seq!==loadSeq)return;
   for(const s of nextShockSetup.states){
    const owner=s.owner??s.stated;
    if(owner)nextStatesByKey.set(surfaceDefinitionKey(owner.definitionId,owner.version),s);
   }
  }
  if(snap&&loadedProducts.rows.length){
   const bindingProducts:VolSurfaceProductRef[]=loadedProducts.rows.map(p=>({referenceCatalogId:p.catalogId,referenceRevisionId:p.revisionId,code:p.code}));
   nextBindingSetup=await o.api<BindingSetupResponse>('vol-surface-bindings/setup',{snapshotId:snap,products:bindingProducts});
   if(seq!==loadSeq)return;
   for(const s of nextBindingSetup.states){
    const p=s.product??s.stated;
    if(p)nextBindingStatesByKey.set(volSurfaceProductKey(p),s);
   }
  }
  library=nextLibrary;
  products=loadedProducts.rows;
  productsTruncated=loadedProducts.truncated;
  statesByKey=nextStatesByKey;
  shockSetup=nextShockSetup;
  bindingStatesByKey=nextBindingStatesByKey;
  bindingSetup=nextBindingSetup;
  const unavailable=o.authoringUnavailable();
  fresh.hidden=!library.canEdit||!!unavailable;
  loaded=true;
  renderGrid();
  renderBindingsGrid();
  const target=selectTarget??(opened?{id:opened.id,version:opened.version}:undefined);
  if(target){
   const found=library.definitions.find(d=>d.id===target.id&&d.version===target.version);
   if(found){
    await openDefinition(found);
    if(seq!==loadSeq)return;
   }else if(!creating){++openSeq;opened=undefined;openedHistory=undefined;detail.hidden=true;}
  }else if(!creating){++openSeq;opened=undefined;openedHistory=undefined;detail.hidden=true;}
  const bindingTarget=selectBindingProduct??openedBindingProduct;
  if(bindingTarget){
   const foundProduct=productRefs().find(p=>volSurfaceProductKey(p)===volSurfaceProductKey(bindingTarget));
   if(foundProduct){
    await openBinding(foundProduct);
    if(seq!==loadSeq)return;
   }else{++bindingSeq;openedBindingProduct=undefined;openedBindingHistory=undefined;bindingDetail.hidden=true;}
  }else{++bindingSeq;openedBindingProduct=undefined;openedBindingHistory=undefined;bindingDetail.hidden=true;}
  sync();
 }

 let formEditable=false;
 let formCodeLocked=true;
 let formProductLocked=true;
 let headHasEffectiveAt=false;
 let bindingHeadHasEffectiveAt=false;

 function sync(){
  const busy=o.isBusy();
  fresh.disabled=busy;
  reloadBtn.disabled=busy;
  codeInput.disabled=busy||formCodeLocked;
  productSelect.disabled=busy||formProductLocked;
  nameInput.disabled=busy||!formEditable;
  modelSelect.disabled=busy||!formEditable;
  solverSelect.disabled=busy||!formEditable;
  wingRuleSelect.disabled=busy||!formEditable;
  publishBasis.disabled=busy;
  publishShock.disabled=busy;
  saveBtn.disabled=busy;
  publishBtn.disabled=busy;
  shockBasis.disabled=busy;
  shockAmount.disabled=busy;
  shockFromStart.disabled=busy||headHasEffectiveAt;
  shockEffective.disabled=busy;
  shockReason.disabled=busy;
  shockRecordBtn.disabled=busy;
  bindingDefSelect.disabled=busy;
  bindingFromStart.disabled=busy||bindingHeadHasEffectiveAt;
  bindingEffective.disabled=busy;
  bindingReason.disabled=busy;
  bindingRecordBtn.disabled=busy;
 }

 function renderDetailControls(editable:boolean,codeLocked:boolean,productLocked:boolean){
  formEditable=editable;formCodeLocked=codeLocked;formProductLocked=productLocked;
  sync();
 }

 function refresh(){
  if(!loaded)return;
  renderGrid();
  renderBindingsGrid();
  if(opened&&!creating){
   detailMeta.textContent=detailMetaText(opened);
   if(openedHistory)renderShockHistory(opened,openedHistory);
  }
  if(openedBindingProduct&&openedBindingHistory){
   renderBindingHistory(openedBindingProduct,openedBindingHistory);
  }
 }

 function reset(){
  ++loadSeq;++openSeq;++bindingSeq;
  loaded=false;creating=false;opened=undefined;openedHistory=undefined;openedBindingProduct=undefined;openedBindingHistory=undefined;
  library={catalogId:'',definitions:[],canEdit:false,canPublish:false};
  products=[];productsTruncated=false;statesByKey=new Map();shockSetup=undefined;bindingStatesByKey=new Map();bindingSetup=undefined;
  pendingSave=undefined;pendingPublish=undefined;pendingShock=undefined;pendingBinding=undefined;
  headHasEffectiveAt=false;bindingHeadHasEffectiveAt=false;renderDetailControls(false,true,true);
  wingRuleSelect.value='';
  publishBasis.value='';publishShock.value='';syncShockBasisCopy('',publishShock,publishHelp,'Required on publish: ');
  shockBasis.value='';shockAmount.value='';syncShockBasisCopy('',shockAmount,shockHelp,'Explicit shock: ');
  bindingEffective.value='';bindingReason.value='';bindingFromStart.checked=false;bindingEffectiveRow.hidden=false;bindingForm.hidden=true;
  listHost.replaceChildren();detail.hidden=true;emptyNote.hidden=true;
  bindingsListHost.replaceChildren();bindingDetail.hidden=true;bindingsEmpty.hidden=true;bindingsTruncated.hidden=true;clearMessages();
 }

 return {element,load,reset,sync,refresh,read:()=>loaded,contextChanged:()=>{++loadSeq;loaded=false;pendingSave=undefined;pendingPublish=undefined;pendingShock=undefined;pendingBinding=undefined;}};
}
