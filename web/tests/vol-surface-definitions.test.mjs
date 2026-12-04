import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';
import {
 volModelLabel,
 solverPolicyLabel,
 transportWingRuleLabel,
 volShockDefaultText,
 volShockDefaultInput,
 volSurfaceDefinitionRows,
 volSurfaceBindingRows,
 volSurfaceProductKey,
 volSurfaceDefinitionChoiceLabel,
 parseSurfaceDefinitionValue,
} from '../dist/vol-surface-definitions-model.js';

const DEF_ID='11111111-1111-4111-8111-111111111111';
const REF_CAT='22222222-2222-4222-8222-222222222222';
const REF_REV='33333333-3333-4333-8333-333333333333';

test('model, solver policy and transport wing rule labels map to readable names and refuse unknown identifiers',()=>{
 assert.equal(volModelLabel('smile_quadratic_log_moneyness_v1'),'Quadratic log-moneyness smile · version 1');
 assert.equal(solverPolicyLabel('american_futures_option_crr_v1'),'Cox–Ross–Rubinstein binomial tree (American)');
 assert.equal(solverPolicyLabel('european_futures_option_black76_v1'),'Black-76 formula (European)');
 assert.equal(transportWingRuleLabel(null),'None (sticky strike only)');
 assert.equal(transportWingRuleLabel(undefined),'None (sticky strike only)');
 assert.equal(transportWingRuleLabel(''),'None (sticky strike only)');
 assert.equal(transportWingRuleLabel('model_continuation_v1'),'Model continuation (v1)');
 assert.equal(transportWingRuleLabel('refuse'),'Refuse outside fitted strikes');
 assert.throws(()=>volModelLabel('unknown_model_v1'),/Unsupported volatility model/);
 assert.throws(()=>solverPolicyLabel('unknown_policy_v1'),/Unsupported option solver policy/);
 assert.throws(()=>transportWingRuleLabel('flat_extrapolation'),/Unsupported transport wing rule/);
});

test('volatility shock default text formats exact decimals without float arithmetic and input refuses blank values or bases',()=>{
 assert.equal(volShockDefaultText({basis:'absolute',amount:'0.01'}),'±0.01 (±1.00 vol pts)');
 assert.equal(volShockDefaultText({basis:'absolute',amount:'0.025'}),'±0.025 (±2.50 vol pts)');
 assert.equal(volShockDefaultText({basis:'absolute',amount:'0.005'}),'±0.005 (±0.50 vol pts)');
 assert.equal(volShockDefaultText({basis:'relative',amount:'0.05'}),'±0.05 (±5.00% relative)');
 assert.equal(volShockDefaultText({basis:'relative',amount:'0.025'}),'±0.025 (±2.50% relative)');
 assert.deepEqual(volShockDefaultInput(' 0.02 ','absolute'),{basis:'absolute',amount:'0.02'});
 assert.deepEqual(volShockDefaultInput(' 0.05 ','relative'),{basis:'relative',amount:'0.05'});
 assert.throws(()=>volShockDefaultInput('0.01',''),/shock basis/i);
 assert.throws(()=>volShockDefaultInput('0.01',undefined),/shock basis/i);
 assert.throws(()=>volShockDefaultInput('0.01','bogus'),/shock basis/i);
 assert.throws(()=>volShockDefaultInput('','absolute'),/Enter the default volatility shock/);
 assert.throws(()=>volShockDefaultInput('   ','relative'),/Enter the default relative volatility shock/);
});

test('definition table rows and choice labels present readable fields with zero raw implementation ids',()=>{
 const def={
  id:DEF_ID,version:1,generation:1,state:'published',code:'nymex_on_default',name:'NYMEX Natural Gas Option Surface',
  product:{referenceCatalogId:REF_CAT,referenceRevisionId:REF_REV,code:'nymex_on',name:'NYMEX Henry Hub Natural Gas Option',exerciseStyle:'american'},
  model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1',
  transportWingRule:'model_continuation_v1',
  publicationOrder:5,publishedAt:'2026-10-16T16:00:00Z',knownFrom:'2026-10-16T16:00:01Z',
  activeShockDefault:{id:'44444444-4444-4444-8444-444444444444',revision:2,default:{basis:'absolute',amount:'0.02'},effectiveAt:'2026-10-16T16:00:00Z',knownAt:'2026-10-16T16:01:00Z',reason:'Desk step'},
 };
 const rows=volSurfaceDefinitionRows([def],new Map([[`${DEF_ID}|1`,{status:'configured',headRevision:2,selected:def.activeShockDefault}]]));
 assert.equal(rows.length,1);
 assert.deepEqual(rows[0],[
  'NYMEX Natural Gas Option Surface',
  'nymex_on_default',
  'NYMEX Henry Hub Natural Gas Option',
  'Quadratic log-moneyness smile · version 1',
  'Cox–Ross–Rubinstein binomial tree (American)',
  'Model continuation (v1)',
  'Published',
  '1',
  '±0.02 (±2.00 vol pts) · rev 2',
 ]);
 assert.doesNotMatch(rows[0].join(' '),/smile_quadratic_log_moneyness_v1|american_futures_option_crr_v1|model_continuation_v1/);
 assert.equal(volSurfaceDefinitionChoiceLabel(def),'NYMEX Natural Gas Option Surface · v1 · ±0.02 (±2.00 vol pts)');
 assert.deepEqual(parseSurfaceDefinitionValue(`${DEF_ID}|1`),{id:DEF_ID,version:1});
 assert.equal(parseSurfaceDefinitionValue(''),null);
});

test('product binding table rows format bound and unbound option products without raw ids',()=>{
 const on={referenceCatalogId:REF_CAT,referenceRevisionId:REF_REV,code:'nymex_on',name:'NYMEX Henry Hub Natural Gas Option',exerciseStyle:'american'};
 const lo={referenceCatalogId:REF_CAT,referenceRevisionId:REF_REV,code:'nymex_lo',name:'NYMEX Crude Oil Option',exerciseStyle:'american'};
 const states=new Map([
  [volSurfaceProductKey(on),{
   status:'bound',headRevision:1,
   selected:{
    id:'55555555-5555-4555-8555-555555555555',product:on,revision:1,previousId:null,
    definition:{id:DEF_ID,version:1,code:'nymex_on_default',name:'NYMEX Natural Gas Option Surface',model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1'},
    effectiveAt:null,knownAt:'2026-10-16T16:00:01Z',reason:'Initial binding',
   },
  }],
  [volSurfaceProductKey(lo),{status:'unbound',headRevision:0,selected:null}],
 ]);
 const rows=volSurfaceBindingRows([on,lo],states,iso=>iso,true);
 assert.deepEqual(rows,[
  ['NYMEX Henry Hub Natural Gas Option','nymex_on','American','Bound','NYMEX Natural Gas Option Surface · v1','1','From the product\'s start'],
  ['NYMEX Crude Oil Option','nymex_lo','American','Unbound','—','—','—'],
 ]);
 const noCloseRows=volSurfaceBindingRows([on],new Map(),iso=>iso,false);
 assert.equal(noCloseRows[0][3],'No close selected');
 assert.doesNotMatch(rows.flat().join(' '),/smile_quadratic_log_moneyness_v1|american_futures_option_crr_v1/);
});

const page='<link rel="stylesheet" href="/app.css"><section id="vol-surface-definitions-page"></section>';
test('Surface definitions renders definitions and product bindings in shared filterable tables, saves drafts, requires explicit publish shock, and records dated revisions without raw ids',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 const result=await evaluate(`(async()=>{
  const {setupVolSurfaceDefinitionEditor}=await import('/vol-surface-definitions.js');
  const calls=[],errors=[];
  addEventListener('unhandledrejection',e=>errors.push(String(e.reason)));
  addEventListener('error',e=>errors.push(String(e.error)));
  const catalogId='10000000-0000-4000-8000-000000000001';
  const refCatalog='20000000-0000-4000-8000-000000000002';
  const refRevision='30000000-0000-4000-8000-000000000003';
  const defId='40000000-0000-4000-8000-000000000004';
  const rev1Id='50000000-0000-4000-8000-000000000005';
  const rev2Id='60000000-0000-4000-8000-000000000006';
  const bind1Id='70000000-0000-4000-8000-000000000007';
  let canEdit=true,canPublish=false,holdDefs=null,failNextBindingHistory=false,forceMoreProducts=false;
  const defs=[];
  const revisions=[{id:rev1Id,owner:{catalogId,definitionId:defId,version:1},revision:1,previousId:null,default:{basis:'absolute',amount:'0.01'},effectiveAt:null,knownAt:'2026-10-16T16:00:00Z',reason:'Published with the volatility surface definition.'}];
  const bindingRevisions=[];
  const api=async(path,body)=>{
   calls.push({path,body});
   if(path.startsWith('reference/catalog')){
    const offset=Number(new URLSearchParams(path.split('?')[1]).get('offset')??'0');
    const code=offset===0?'nymex_on':'nymex_extra_'+offset;
    return {definitionRevisionId:'d',referenceRevision:{catalogId:refCatalog,revisionId:refRevision},
     rows:[{catalog_id:refCatalog,revision_id:refRevision,code,name:offset===0?'NYMEX Henry Hub Natural Gas Option':'Synthetic Option '+offset,exercise_style:'american'}],
     offset,pageSize:1,hasMore:forceMoreProducts};
   }
   if(path==='vol-surface-definitions'){
    if(holdDefs){const gate=holdDefs;holdDefs=null;await gate;}
    return {catalogId,definitions:structuredClone(defs),canEdit,canPublish};
   }
   if(path==='vol-surface-definitions/save'){
    const next={id:body.id??defId,version:1,generation:(body.generation??0)+1,state:'draft',code:body.definition.code,name:body.definition.name,
     product:{...body.definition.product,name:'NYMEX Henry Hub Natural Gas Option',exerciseStyle:'american'},
     model:body.definition.model,solverPolicy:body.definition.solverPolicy,transportWingRule:body.definition.transportWingRule??null,
     publicationOrder:null,publishedAt:null,knownFrom:null};
    const idx=defs.findIndex(d=>d.id===next.id&&d.version===next.version);
    if(idx>=0)defs[idx]=next;else defs.push(next);
    return {requestId:body.requestId,id:next.id,version:next.version,generation:next.generation,state:'draft'};
   }
   if(path==='vol-surface-definitions/publish'){
    const d=defs.find(x=>x.id===body.id&&x.version===body.version);
    d.state='published';d.publicationOrder=10;d.publishedAt='2026-10-16T16:00:00Z';d.knownFrom='2026-10-16T16:00:01Z';
    return {requestId:body.requestId,id:d.id,version:d.version,generation:d.generation,state:'published',publicationOrder:10,
     shockDefault:{id:rev1Id,owner:{catalogId,definitionId:d.id,version:d.version},revision:1,effectiveAt:null,default:body.shockDefault,changed:true}};
   }
   if(path==='vol-surface-shock-defaults/setup'){
    return {context:{effectiveOn:'2026-10-16',knownThrough:10,knownAt:'2026-10-16T16:00:01Z',contextId:'ctx'},asOf:'2026-10-16T16:00:00Z',canEdit:canPublish,
     bases:['absolute','relative'],states:body.owners.map(owner=>({stated:owner,owner,status:'configured',selected:revisions[0],headRevision:revisions[0].revision}))};
   }
   if(path==='vol-surface-shock-defaults/history'){
    return {owner:body.owner,revisions:structuredClone(revisions),hasMore:false};
   }
   if(path==='vol-surface-shock-defaults/record'){
    revisions.unshift({id:rev2Id,owner:body.command.owner,revision:2,previousId:rev1Id,default:body.command.default,effectiveAt:body.command.effectiveAt,knownAt:'2026-10-16T16:05:00Z',reason:body.command.reason});
    return {requestId:body.command.requestId,id:rev2Id,owner:body.command.owner,revision:2,effectiveAt:body.command.effectiveAt,default:body.command.default,changed:true};
   }
   if(path==='vol-surface-bindings/setup'){
    return {context:{effectiveOn:'2026-10-16',knownThrough:10,knownAt:'2026-10-16T16:00:01Z',contextId:'ctx'},asOf:'2026-10-16T16:00:00Z',canEdit:canPublish,
     states:body.products.map(product=>({stated:product,product,status:bindingRevisions.length?'bound':'unbound',selected:bindingRevisions[0]??null,headRevision:bindingRevisions[0]?.revision??0}))};
   }
   if(path==='vol-surface-bindings/history'){
    if(failNextBindingHistory){failNextBindingHistory=false;throw Error('Simulated history failure');}
    return {product:body.product,revisions:structuredClone(bindingRevisions),hasMore:false};
   }
   if(path==='vol-surface-bindings/record'){
    const def=defs.find(x=>x.id===body.command.definition.id&&x.version===body.command.definition.version);
    const rev={id:bind1Id,product:body.command.product,revision:bindingRevisions.length+1,previousId:bindingRevisions[0]?.id??null,
     definition:{id:def.id,version:def.version,code:def.code,name:def.name,model:def.model,solverPolicy:def.solverPolicy},
     effectiveAt:body.command.effectiveAt,knownAt:'2026-10-16T16:06:00Z',reason:body.command.reason};
    bindingRevisions.unshift(rev);
    return {requestId:body.command.requestId,id:rev.id,product:rev.product,revision:rev.revision,definition:rev.definition,effectiveAt:rev.effectiveAt,changed:true};
   }
   if(path==='time/parse')return {instant:'2026-10-16T16:00:00Z'};
   throw Error('Unexpected '+path);
  };
  const editor=setupVolSurfaceDefinitionEditor({
   api,run:async fn=>{try{await fn();}catch{}},snapshotId:()=>'snap',zone:()=>'UTC',isBusy:()=>false,authoringUnavailable:()=>null,
  });
  document.getElementById('vol-surface-definitions-page').append(editor.element);
  await editor.load();
  const $=s=>document.querySelector(s);
  const wait=ms=>new Promise(r=>setTimeout(r,ms));

  // Editor starts blank: saving without required fields submits nothing, and transport wing rule starts explicitly blank.
  $('#vol-surface-def-new').click();
  const initialWingBlank=$('#vol-surface-def-wing-rule').value==='';
  $('#vol-surface-def-save').click();await wait(20);
  const blankSaves=calls.filter(c=>c.path==='vol-surface-definitions/save').length;

  // Fill explicit terms (including transport wing rule) and save draft.
  $('#vol-surface-def-code').value='nymex_on_desk';
  $('#vol-surface-def-name').value='NYMEX ON Desk';
  $('#vol-surface-def-product').value=refCatalog+'|'+refRevision+'|nymex_on';
  $('#vol-surface-def-product').dispatchEvent(new Event('change'));
  $('#vol-surface-def-model').value='smile_quadratic_log_moneyness_v1';
  $('#vol-surface-def-solver').value='american_futures_option_crr_v1';
  $('#vol-surface-def-wing-rule').value='model_continuation_v1';
  $('#vol-surface-def-save').click();await wait(50);
  const savedCall=calls.find(c=>c.path==='vol-surface-definitions/save');
  const gridPresent=!!$('#vol-surface-def-list .tabulator');
  const publishHiddenForEditor=$('#vol-surface-def-publish').hidden;

  // Switch to approver (canEdit=false, canPublish=true) and reload.
  canEdit=false;canPublish=true;
  await editor.load();await wait(50);
  // Click the row in the shared data grid to open the draft.
  $('#vol-surface-def-list .tabulator-row').click();await wait(50);
  // Publish without shock basis/amount must refuse locally without calling API (zero silent default).
  const initialShockBlank=$('#vol-surface-def-publish-basis').value===''&&$('#vol-surface-def-publish-shock').value==='';
  $('#vol-surface-def-publish').click();await wait(20);
  const pubCallsBefore=calls.filter(c=>c.path==='vol-surface-definitions/publish').length;

  $('#vol-surface-def-publish-basis').value='absolute';
  $('#vol-surface-def-publish-basis').dispatchEvent(new Event('change'));
  $('#vol-surface-def-publish-shock').value='0.01';
  $('#vol-surface-def-publish').click();await wait(80);
  const pubCall=calls.find(c=>c.path==='vol-surface-definitions/publish');
  const historyGridPresent=!!$('#vol-surface-def-shock-history .tabulator');

  // Record a dated relative revision 2 (0.05) from the shock-default panel.
  $('#vol-surface-shock-basis').value='relative';
  $('#vol-surface-shock-basis').dispatchEvent(new Event('change'));
  $('#vol-surface-shock-amount').value='0.05';
  $('#vol-surface-shock-from-start').checked=true;
  $('#vol-surface-shock-from-start').dispatchEvent(new Event('change'));
  $('#vol-surface-shock-reason').value='Desk relative calibration step';
  $('#vol-surface-shock-record').click();await wait(80);
  const recCall=calls.find(c=>c.path==='vol-surface-shock-defaults/record');

  // Product bindings grid: open nymex_on, verify target definition starts blank, refuse blank submit, then bind rev 1.
  const bindingGridPresent=!!$('#vol-surface-binding-list .tabulator');
  $('#vol-surface-binding-list .tabulator-row').click();await wait(60);
  const bindingDefStartsBlank=$('#vol-surface-binding-definition').value==='';
  $('#vol-surface-binding-record').click();await wait(20);
  const blankBindingCalls=calls.filter(c=>c.path==='vol-surface-bindings/record').length;
  $('#vol-surface-binding-definition').value=defId+'|1';
  $('#vol-surface-binding-from-start').checked=true;
  $('#vol-surface-binding-from-start').dispatchEvent(new Event('change'));
  $('#vol-surface-binding-reason').value='Bind ON desk surface for valuation';
  $('#vol-surface-binding-record').click();await wait(80);
  const bindingRecCall=calls.find(c=>c.path==='vol-surface-bindings/record');
  const bindingHistoryPresent=!!$('#vol-surface-binding-history .tabulator');
  const pageText=document.getElementById('vol-surface-definitions-page').innerText;

  // M4: opening a binding clears any prior effective timestamp and keeps the form hidden if history load fails.
  $('#vol-surface-binding-effective').value='2026-10-16 16:00';
  failNextBindingHistory=true;
  $('#vol-surface-binding-list .tabulator-row').click();await wait(50);
  const bindingEffectiveCleared=$('#vol-surface-binding-effective').value==='';
  const bindingFormHiddenOnFail=$('#vol-surface-binding-form').hidden;

  // L4: hitting the 10-page product cap surfaces the truncation notice.
  forceMoreProducts=true;
  await editor.load();
  const truncationNoticeVisible=!$('#vol-surface-binding-truncated').hidden;
  forceMoreProducts=false;

  // M4: reset() invalidates an in-flight load() so stale data never paints after reset.
  let releaseLoad;
  holdDefs=new Promise(r=>{releaseLoad=r;});
  const staleLoad=editor.load();
  editor.reset();
  releaseLoad();
  await staleLoad;
  const resetStayedEmpty=!editor.read()&&!$('#vol-surface-def-list .tabulator')&&$('#vol-surface-binding-truncated').hidden;
  await editor.load({id:defId,version:1});

  // Finding #6: refresh() re-renders cached histories synchronously with zero extra network requests.
  const histCallsBeforeRefresh=calls.filter(c=>c.path==='vol-surface-shock-defaults/history'||c.path==='vol-surface-bindings/history').length;
  editor.refresh();
  const histCallsAfterRefresh=calls.filter(c=>c.path==='vol-surface-shock-defaults/history'||c.path==='vol-surface-bindings/history').length;

  // Finding #7: published definition with null knownFrom still displays Published (never Draft).
  defs[0].knownFrom=null;
  await editor.load({id:defId,version:1});
  const pendingMeta=$('#vol-surface-def-meta').textContent;

  return {
   initialWingBlank,
   blankSaves,
   savedCode:savedCall?.body?.definition?.code,
   savedWingRule:savedCall?.body?.definition?.transportWingRule,
   gridPresent,
   publishHiddenForEditor,
   initialShockBlank,
   pubCallsBefore,
   pubShock:pubCall?.body?.shockDefault,
   historyGridPresent,
   recBasis:recCall?.body?.command?.default?.basis,
   recAmount:recCall?.body?.command?.default?.amount,
   recReason:recCall?.body?.command?.reason,
   bindingGridPresent,
   bindingDefStartsBlank,
   blankBindingCalls,
   bindingDefId:bindingRecCall?.body?.command?.definition?.id,
   bindingReason:bindingRecCall?.body?.command?.reason,
   bindingHistoryPresent,
   bindingEffectiveCleared,
   bindingFormHiddenOnFail,
   truncationNoticeVisible,
   resetStayedEmpty,
   hasRawIds:/smile_quadratic_log_moneyness_v1|american_futures_option_crr_v1|model_continuation_v1/.test(pageText),
   showsWingRule:pageText.includes('Model continuation (v1)'),
   showsUpdated:pageText.includes('±0.05 (±5.00% relative)'),
   showsBound:pageText.includes('NYMEX ON Desk · v1'),
   refreshNetworkCalls:histCallsAfterRefresh-histCallsBeforeRefresh,
   pendingPublishedMeta:/^Published · pending knowledge certification/.test(pendingMeta),
   errors,
  };
 })()`);
 assert.deepEqual(result,{
  initialWingBlank:true,
  blankSaves:0,
  savedCode:'nymex_on_desk',
  savedWingRule:'model_continuation_v1',
  gridPresent:true,
  publishHiddenForEditor:true,
  initialShockBlank:true,
  pubCallsBefore:0,
  pubShock:{basis:'absolute',amount:'0.01'},
  historyGridPresent:true,
  recBasis:'relative',
  recAmount:'0.05',
  recReason:'Desk relative calibration step',
  bindingGridPresent:true,
  bindingDefStartsBlank:true,
  blankBindingCalls:0,
  bindingDefId:'40000000-0000-4000-8000-000000000004',
  bindingReason:'Bind ON desk surface for valuation',
  bindingHistoryPresent:true,
  bindingEffectiveCleared:true,
  bindingFormHiddenOnFail:true,
  truncationNoticeVisible:true,
  resetStayedEmpty:true,
  hasRawIds:false,
  showsWingRule:true,
  showsUpdated:true,
  showsBound:true,
  refreshNetworkCalls:0,
  pendingPublishedMeta:true,
  errors:[],
 });
}));
