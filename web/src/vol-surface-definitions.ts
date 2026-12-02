// D507 (Increment 1): versioned volatility surface definitions and dated absolute default volatility shocks.
// Presentation only: all validation, solver parity, authority and bitemporal resolution live in OpenEtrm.Api and PostgreSQL.
import {emptyGridLayout,renderDataGrid} from './data-grid.js';
import {displayInstant,distinctChoices,friendly,publicText,referenceName} from './market-view.js';
import {zonedField} from './user-time.js';
import {
 type VolSurfaceDefinitionSelection,
 type VolSurfaceDefinitionVersion,
 type VolSurfaceProductRef,
 type VolSurfaceShockDefault,
 type VolSurfaceShockDefaultRevision,
 type VolSurfaceShockDefaultState,
 type VolSurfaceShockOwner,
 parseSurfaceDefinitionValue,
 solverPolicyLabel,
 surfaceDefinitionKey,
 volModelLabel,
 volShockDefaultInput,
 volShockDefaultText,
 volSurfaceDefinitionChoiceLabel,
 volSurfaceDefinitionRows,
} from './vol-surface-definitions-model.js';

export {
 type VolSurfaceDefinitionSelection,
 type VolSurfaceDefinitionVersion,
 type VolSurfaceProductRef,
 type VolSurfaceShockDefault,
 type VolSurfaceShockDefaultRevision,
 type VolSurfaceShockDefaultState,
 type VolSurfaceShockOwner,
 parseSurfaceDefinitionValue,
 solverPolicyLabel,
 surfaceDefinitionKey,
 volModelLabel,
 volShockDefaultInput,
 volShockDefaultText,
 volSurfaceDefinitionChoiceLabel,
 volSurfaceDefinitionRows,
};

type Api=<T>(path:string,body?:unknown)=>Promise<T>;

type LibraryResponse={catalogId:string;definitions:VolSurfaceDefinitionVersion[];canEdit:boolean;canPublish:boolean};
type ShockSetupResponse={context:unknown;asOf:string;states:VolSurfaceShockDefaultState[];canEdit:boolean;bases:string[]};
type ShockHistoryResponse={owner:VolSurfaceShockOwner;revisions:VolSurfaceShockDefaultRevision[];hasMore:boolean};
type ProductRow={catalogId:string;revisionId:string;code:string;name:string;exerciseStyle:string};

function el<K extends keyof HTMLElementTagNameMap>(tag:K,text?:string):HTMLElementTagNameMap[K]{
 const node=document.createElement(tag);if(text!==undefined)node.textContent=publicText(text);return node;
}

/**
 * Surface definitions (Reference Data › Curves › Surface definitions): governed under ReadMarketData, WriteMarketDefinitions
 * and SealMarketDefinitions with no ReadTrades required. Lists all visible definitions in the shared filterable DataGrid;
 * selecting a row opens its immutable/draft details, atomic publish (with required absolute default shock) and dated shock history.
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
 const intro=el('p','Versioned volatility surface definitions pin an option product, volatility model and solver policy. Publishing requires an explicit absolute default volatility shock; subsequent default shock changes are recorded as dated revisions.');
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
 );

 // Atomic publish requires an explicit absolute initial default volatility shock (never pre-filled on a new definition).
 const publishBox=el('fieldset');publishBox.className='curve-definition-section';publishBox.id='vol-surface-def-publish-box';publishBox.hidden=true;
 const publishShock=el('input');publishShock.id='vol-surface-def-publish-shock';publishShock.type='text';publishShock.inputMode='decimal';publishShock.maxLength=45;publishShock.autocomplete='off';publishShock.placeholder='e.g. 0.01 (1.00 vol pt)';
 const publishHelp=el('p','Required on publish: positive annualized volatility amount below 1 with an exact half step (0.01 = 1.00 vol pt).');publishHelp.className='field-help';
 publishBox.append(el('legend','Initial default volatility shock (required to publish)'),fieldRow('Absolute volatility amount',publishShock,publishHelp));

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
 const shockAmount=el('input');shockAmount.id='vol-surface-shock-amount';shockAmount.type='text';shockAmount.inputMode='decimal';shockAmount.maxLength=45;shockAmount.autocomplete='off';shockAmount.placeholder='e.g. 0.02 (2.00 vol pts)';
 const shockFromStart=el('input');shockFromStart.id='vol-surface-shock-from-start';shockFromStart.type='checkbox';
 const shockEffective=el('input');shockEffective.id='vol-surface-shock-effective';
 const shockEffectiveRow=fieldRow('Effective',shockEffective);
 const shockInstant=zonedField(shockEffective,o.zone,o.api);
 const shockReason=el('input');shockReason.id='vol-surface-shock-reason';shockReason.type='text';shockReason.maxLength=500;shockReason.placeholder='Reason for default volatility shock change';
 const shockRecordBtn=el('button','Record shock default revision');shockRecordBtn.type='submit';shockRecordBtn.id='vol-surface-shock-record';
 const shockError=el('p');shockError.className='field-error';shockError.id='vol-surface-shock-error';shockError.hidden=true;
 const startLabel=el('label');startLabel.append(shockFromStart,' From the definition\'s start');
 shockForm.append(
  fieldRow('Absolute volatility amount',shockAmount),
  startLabel,
  shockEffectiveRow,
  fieldRow('Reason',shockReason),
  shockRecordBtn,
  shockError,
 );
 shockFromStart.onchange=()=>{shockEffectiveRow.hidden=shockFromStart.checked;};
 shockSection.append(shockHeading,shockStatus,shockHistoryHost,shockMore,shockForm);

 detail.append(detailTitle,detailMeta,form,shockSection);
 element.append(heading,intro,toolbar,listHost,emptyNote,detail);

 let library:LibraryResponse={catalogId:'',definitions:[],canEdit:false,canPublish:false};
 let products:ProductRow[]=[];
 let statesByKey=new Map<string,VolSurfaceShockDefaultState>();
 let shockSetup:ShockSetupResponse|undefined;
 let opened:VolSurfaceDefinitionVersion|undefined;
 let openedHistory:ShockHistoryResponse|undefined;
 let creating=false;
 let loaded=false;
 let openSeq=0;
 let gridLayout=emptyGridLayout();
 let historyLayout=emptyGridLayout();
 let pendingSave:{body:string;requestId:string}|undefined;
 let pendingPublish:{body:string;requestId:string}|undefined;
 let pendingShock:{body:string;requestId:string}|undefined;

 function clearMessages(){errorNote.hidden=true;errorNote.textContent='';status.textContent='';shockError.hidden=true;shockError.textContent='';}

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
   ['Name','Code','Product','Model','Solver policy','State','Version','Active default shock'],
   rows,[6],o.isBusy,
   {
    keys:['name','code','product','model','solver','state','version','shock'],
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
  shockAmount.value='';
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
  publishShock.value='';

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
  detailMeta.textContent='Choose an exact listed option product, volatility model and matching solver policy. Nothing is pre-filled.';
  codeInput.value='';
  nameInput.value='';
  renderProductOptions('');
  modelSelect.value='';
  solverSelect.value='';
  headHasEffectiveAt=false;
  renderDetailControls(true,false,false);
  saveBtn.hidden=false;saveBtn.textContent='Save draft';
  publishBox.hidden=true;publishBtn.hidden=true;publishShock.value='';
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
  if(!code||!name||prodParts.length!==3||!model||!solverPolicy){
   errorNote.textContent='Complete code, name, option product, volatility model and solver policy before saving.';
   errorNote.hidden=false;return;
  }
  const body={
   definition:{code,name,product:{referenceCatalogId:prodParts[0],referenceRevisionId:prodParts[1],code:prodParts[2]},model,solverPolicy},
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
  try{shockDefault=volShockDefaultInput(publishShock.value);}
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
   const stated=volShockDefaultInput(shockAmount.value);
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

 async function loadProducts(){
  const snap=o.snapshotId();
  const collected:ProductRow[]=[];
  let offset=0;
  for(let pageIndex=0;pageIndex<10;pageIndex++){
   const params=new URLSearchParams({table:'futures_option_products',offset:String(offset)});
   if(snap)params.set('snapshotId',snap);
   const page=await o.api<{referenceRevision?:{catalogId:string;revisionId:string};rows:Record<string,unknown>[];offset:number;pageSize:number;hasMore:boolean}>('reference/catalog?'+params);
   for(const r of page.rows){
    const catalogId=String(r.catalog_id??page.referenceRevision?.catalogId??'');
    const revisionId=String(r.revision_id??page.referenceRevision?.revisionId??'');
    if(!catalogId||!revisionId)continue;
    collected.push({catalogId,revisionId,code:String(r.code),name:String(r.name??r.code),exerciseStyle:typeof r.exercise_style==='string'?r.exercise_style:''});
   }
   if(!page.hasMore)break;
   offset=page.offset+page.pageSize;
  }
  products=collected;
 }

 async function load(selectTarget?:VolSurfaceDefinitionSelection){
  clearMessages();
  library=await o.api<LibraryResponse>('vol-surface-definitions');
  await loadProducts();
  const published=library.definitions.filter(d=>d.state==='published');
  statesByKey=new Map();
  shockSetup=undefined;
  const snap=o.snapshotId();
  if(snap&&published.length){
   const owners:VolSurfaceShockOwner[]=published.map(d=>({catalogId:library.catalogId,definitionId:d.id,version:d.version}));
   shockSetup=await o.api<ShockSetupResponse>('vol-surface-shock-defaults/setup',{snapshotId:snap,owners});
   for(const s of shockSetup.states){
    const owner=s.owner??s.stated;
    if(owner)statesByKey.set(surfaceDefinitionKey(owner.definitionId,owner.version),s);
   }
  }
  const unavailable=o.authoringUnavailable();
  fresh.hidden=!library.canEdit||!!unavailable;
  loaded=true;
  renderGrid();
  const target=selectTarget??(opened?{id:opened.id,version:opened.version}:undefined);
  if(target){
   const found=library.definitions.find(d=>d.id===target.id&&d.version===target.version);
   if(found){await openDefinition(found);return;}
  }
  if(!creating){++openSeq;opened=undefined;openedHistory=undefined;detail.hidden=true;}
  sync();
 }

 let formEditable=false;
 let formCodeLocked=true;
 let formProductLocked=true;
 let headHasEffectiveAt=false;

 function sync(){
  const busy=o.isBusy();
  fresh.disabled=busy;
  reloadBtn.disabled=busy;
  codeInput.disabled=busy||formCodeLocked;
  productSelect.disabled=busy||formProductLocked;
  nameInput.disabled=busy||!formEditable;
  modelSelect.disabled=busy||!formEditable;
  solverSelect.disabled=busy||!formEditable;
  publishShock.disabled=busy;
  saveBtn.disabled=busy;
  publishBtn.disabled=busy;
  shockAmount.disabled=busy;
  shockFromStart.disabled=busy||headHasEffectiveAt;
  shockEffective.disabled=busy;
  shockReason.disabled=busy;
  shockRecordBtn.disabled=busy;
 }

 function renderDetailControls(editable:boolean,codeLocked:boolean,productLocked:boolean){
  formEditable=editable;formCodeLocked=codeLocked;formProductLocked=productLocked;
  sync();
 }

 function refresh(){
  if(!loaded)return;
  renderGrid();
  if(opened&&!creating){
   detailMeta.textContent=detailMetaText(opened);
   if(openedHistory)renderShockHistory(opened,openedHistory);
  }
 }

 function reset(){
  ++openSeq;
  loaded=false;creating=false;opened=undefined;openedHistory=undefined;library={catalogId:'',definitions:[],canEdit:false,canPublish:false};
  products=[];statesByKey=new Map();shockSetup=undefined;pendingSave=undefined;pendingPublish=undefined;pendingShock=undefined;
  headHasEffectiveAt=false;renderDetailControls(false,true,true);
  listHost.replaceChildren();detail.hidden=true;emptyNote.hidden=true;clearMessages();
 }

 return {element,load,reset,sync,refresh,read:()=>loaded,contextChanged:()=>{loaded=false;pendingSave=undefined;pendingPublish=undefined;pendingShock=undefined;}};
}
