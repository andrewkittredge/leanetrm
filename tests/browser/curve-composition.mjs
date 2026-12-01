import {sideSession} from './side-session.mjs';

// Guided controls transport explicit choices; the managed graph supplies every price.
export async function run({command,evaluate,wait,click,set,persona,check,idle,url,fitsWidth,shot}){
 // A tab of the curve's dock; Combine curves is in Configuration.
 const openView=view=>click('#custom-curves-dock-'+view);
 const actor=await sideSession(url,'editor'),directory=await actor.call('workspace/navigation');
 const frame=directory.frames.find(f=>f.at.startsWith('2020-12-18T16:00')&&directory.initialFrameIds.includes(f.id));
 const template=(await actor.call('custom-curves')).templates.find(t=>t.code==='ng_prompt').definition;
 async function publish(code,source){
  await actor.call('profile',{profile:'editor'});const definition=structuredClone(template);definition.code=code;definition.name='Synthetic '+code;
  definition.nodes.find(n=>n.kind==='source').parameters.curve=source;
  const saved=await actor.call('custom-curves/save',{requestId:crypto.randomUUID(),snapshotId:frame.id,definition,layout:{}});
  await actor.call('profile',{profile:'approver'});return actor.call('custom-curves/publish',{snapshotId:frame.id,requestId:crypto.randomUUID(),shockDefault:{basis:'absolute',amount:'0.01',ticks:null},id:saved.id,version:saved.version,generation:saved.generation});
 }
 const first=await publish('browser_blend_base','base_forward'),second=await publish('browser_blend_parent','local_gas');
 const parentPrices=await Promise.all([first,second].map(p=>actor.call('custom-curves/preview',{snapshotId:frame.id,definition:p.definition})));
 const [a,b]=parentPrices.map(p=>p.points[0].price);const numerator=7n*BigInt(a.numerator)*BigInt(b.denominator)+3n*BigInt(b.numerator)*BigInt(a.denominator),denominator=10n*BigInt(a.denominator)*BigInt(b.denominator);
 await command('Runtime.enable');await command('Page.enable');
 // Focus moves the way it does in a focused window, so that focus events reach the page.
 await command('Emulation.setFocusEmulationEnabled',{enabled:true});
 await command('Page.addScriptToEvaluateOnNewDocument',{source:`window.blendReads=[];{const send=window.fetch;window.fetch=async(...args)=>{const response=await send(...args);if(String(args[0]).includes('/custom-curves'))window.blendReads.push({path:String(args[0]),body:args[1]?.body?JSON.parse(args[1].body):null,status:response.status,data:await response.clone().json()});return response;};}`});
 await command('Page.navigate',{url:url+'/'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);
 await persona('editor');const selectedClose=await evaluate("[...document.querySelector('#snapshot').options].find(o=>o.textContent.includes('Dec 18')&&o.textContent.includes('4:00')).value");await set('#snapshot',selectedClose);await wait(idle);await click('#nav-custom-curves');await click('#custom-curves-start-new');await openView('configuration');
 await openView('graph');await evaluate("document.querySelector('#custom-curves-combine').open=true");
 await check('Combine curves is part of Build',"(()=>{const tab=document.querySelector('#custom-curves-tab-graph'),blend=document.querySelector('#curve-blend');return tab.contains(blend)&&!blend.hidden&&blend.localName!=='details'&&document.querySelector('#custom-curves-combine').open;})()");
 await check('a guided curve combination starts with explicit blank policy and ingredient choices',
  "document.querySelector('#curve-blend-aggregation').value===''&&document.querySelector('#curve-blend-alignment').value===''&&document.querySelector('.curve-blend-source').value===''&&document.querySelector('.curve-blend-weight').value===''");
 await set('#custom-curves-code','browser_combined');await set('#custom-curves-name','Synthetic combined curve');
 const choose=async(index,published)=>{const selector=`.curve-blend-row:nth-child(${index}) .curve-blend-source`,choice=await evaluate(`(()=>{const sources=window.blendReads.filter(r=>{const url=new URL(r.path,location.href);return url.pathname==='/api/custom-curves'&&url.searchParams.get('snapshotId')===document.querySelector('#snapshot').value&&r.status===200;}).at(-1).data.contextSources,matches=sources.map((source,index)=>({source,index})).filter(({source})=>source.reference.curveId===${JSON.stringify(published.id)}&&source.reference.version===${published.version}&&source.reference.outputNode===${JSON.stringify(published.definition.output)});if(matches.length!==1)throw Error('Exact blend source is missing');return matches[0];})()`);await set(selector,String(choice.index));return choice.source.reference;};
 const firstSource=await choose(1,first);await set('.curve-blend-weight','7');await click('#curve-blend-add');const secondSource=await choose(2,second);await set('.curve-blend-row:nth-child(2) .curve-blend-weight','3');
 await set('#curve-blend-aggregation','normalized_weighted_mean_v1');await set('#curve-blend-alignment','exact_delivery_intervals_v1');await evaluate("document.querySelector('#curve-blend-build').focus()");await click('#curve-blend-build');
 await check('building installs backend graph, exact references and a readable explanation',"document.querySelectorAll('.custom-curve-node').length===4&&document.querySelector('#custom-curves-template-help').textContent.includes('7 × Synthetic Browser Blend Base (Version 1)')&&document.querySelector('#custom-curves-tab-configuration').hidden&&document.querySelector('#custom-curves-dock-graph').getAttribute('aria-selected')==='true'&&document.activeElement===document.querySelector('#custom-curves-dock-graph')","({active:document.activeElement?.id||document.activeElement?.localName,reads:window.blendReads.filter(r=>r.path.endsWith('/compose')).map(r=>({status:r.status,data:r.data})),error:document.querySelector('#error').textContent,help:document.querySelector('#custom-curves-template-help').textContent,nodes:document.querySelectorAll('.custom-curve-node').length,open:!document.querySelector('#curve-blend').hidden})");
 await check('composition carries each exact selected source and weight into its structured description',`(()=>{const r=window.blendReads.filter(r=>r.path.endsWith('/compose')).at(-1),inputs=${JSON.stringify([{source:firstSource,weight:'7'},{source:secondSource,weight:'3'}])},parts=r.data.descriptionParts.inputs;return JSON.stringify(r.body.composition.inputs)===JSON.stringify(inputs)&&parts.length===2&&parts.every((part,i)=>part.weight===inputs[i].weight&&JSON.stringify(part.source)===JSON.stringify(inputs[i].source)&&part.name===${JSON.stringify([first.definition.name,second.definition.name])}[i]);})()`);
 await click('#custom-curves-preview');
 await check('the computed combination displays the backend price and connected primitive evidence',`(()=>{const r=window.blendReads.filter(r=>r.path.endsWith('/preview')).at(-1),p=r.data.points?.[0]?.price;return r.status===200&&BigInt(p.numerator)*${denominator}n===${numerator}n*BigInt(p.denominator)&&r.data.dependencies.length>0&&!document.querySelector('#custom-curves-result').hidden;})()`,"(()=>{const r=window.blendReads.filter(r=>r.path.endsWith('/preview')).at(-1);return {status:r?.status,data:r?.data,error:document.querySelector('#error').textContent};})()");
 await openView('graph');await set('.curve-blend-weight','6');
 await check('editing proposed ingredients clears the old preview and generated description',"!document.querySelector('#custom-curves-preview-stale').hidden&&document.querySelector('#custom-curves-values').children.length===0&&document.querySelector('#custom-curves-template-help').textContent===''&&document.querySelector('#custom-curves-save').disabled&&document.querySelector('#custom-curves-preview').disabled");
 await openView('configuration');
 await check('unbuilt ingredient changes name the way back to Combine curves from another view',"document.querySelector('#custom-curves-tab-graph').hidden&&document.querySelector('#custom-curves-state #custom-curves-open-combine')?.localName==='button'");
 await click('#custom-curves-open-combine');
 await check('the status shows Combine curves in Build',"!document.querySelector('#custom-curves-tab-graph').hidden&&document.querySelector('#custom-curves-combine').open&&document.querySelector('#custom-curves-dock-graph').getAttribute('aria-selected')==='true'&&document.querySelector('#curve-blend').contains(document.activeElement)");
 await set('.curve-blend-weight','7');await click('#curve-blend-build');await click('#custom-curves-save');
 await check('the ordinary save retains typed graph weights',"(()=>{const r=window.blendReads.filter(r=>r.path.endsWith('/save')).at(-1);return r.status===200&&r.data.definition.nodes.find(n=>n.kind==='weighted_panels').panelWeights.map(w=>w.weight).join()==='7,3';})()");
 // The backend names the saved blend's kind and its ingredients' (D259); each badge carries its label as its accessible name.
 await check('the saved blend is listed under Weighted blend with a badge so named, in its header too, and each ingredient card shows its published curve\'s kind',
  "(async()=>{const catalog=await(await window.workspaceFetch('/api/custom-curves')).json(),entry=document.querySelector('#custom-curves-library [aria-current=true]'),badge=entry?.querySelector('.curve-kind[role=img]'),head=document.querySelector('#custom-curves-kind .curve-kind-md'),cards=[...document.querySelectorAll('.custom-curve-node[data-kind=published_source]')];"+
  "const saved=window.blendReads.filter(r=>r.path.endsWith('/save')).at(-1).data,ingredients=saved.definition.nodes.filter(n=>n.kind==='published_source');"+
  "return saved.kind==='weighted_blend'&&badge?.getAttribute('aria-label')==='Weighted blend'&&badge.title==='Weighted blend'&&!!badge.querySelector('svg[aria-hidden=true]')&&entry.getAttribute('aria-label').includes('Weighted blend')&&"+
  "entry.closest('.custom-curve-kind-group').querySelector('.custom-curve-kind-name').textContent==='Weighted blend'&&head?.getAttribute('aria-label')==='Weighted blend'&&cards.length===2&&"+
  "cards.every(card=>{const node=ingredients.find(n=>n.id===card.dataset.nodeId),kind=catalog.publishedSources.find(s=>JSON.stringify(s.reference)===JSON.stringify(node.publishedSource)).kind,shown=card.querySelector('.custom-curve-node-handle .curve-kind');return shown?.dataset.kind===kind&&shown.getAttribute('aria-label').length>0;});})()",
  "(()=>{const entry=document.querySelector('#custom-curves-library [aria-current=true]');return {entry:entry?.getAttribute('aria-label'),head:document.querySelector('#custom-curves-kind .curve-kind')?.getAttribute('aria-label'),cards:[...document.querySelectorAll('.custom-curve-node[data-kind=published_source] .curve-kind')].map(b=>b.dataset.kind)};})()");
 const saved=await evaluate("window.blendReads.filter(r=>r.path.endsWith('/save')).at(-1).data");
 await openView('graph');await set('.curve-blend-weight','8');await click('#curve-blend-build');await click('#custom-curves-save');
 await check('replacing a selected graph preserves the saved identity and advances its generation',`(()=>{const r=window.blendReads.filter(r=>r.path.endsWith('/save')).at(-1);return r.status===200&&r.body.id===${JSON.stringify(saved.id)}&&r.data.generation===${saved.generation+1};})()`);
 await click('.custom-curve-node[data-node-id=curve_2] p');await click('#custom-curve-remove-node');await click('#custom-curves-preview');
 await check('removing a source prunes its hidden weight and leaves a valid one-input combination',`(()=>{const r=window.blendReads.filter(r=>r.path.endsWith('/preview')).at(-1);return r.status===200&&r.body.definition.nodes.find(n=>n.kind==='weighted_panels').panelWeights.length===1&&r.data.rows[0][1]===${JSON.stringify(parentPrices[0].rows[0][1])};})()`);
 await command('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});await check('guided composition fits a narrow viewport',fitsWidth);await shot('curve-composition');
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1100,deviceScaleFactor:1,mobile:false});
 await openView('graph');await set('.curve-blend-weight','9');
 await evaluate(`{const send=window.fetch;window.fetch=async(...args)=>{const response=await send(...args);if(String(args[0]).split('?')[0]!=='/api/custom-curves'||!window.withoutCombination)return response;const data=await response.clone().json();data.operators=data.operators.filter(op=>op.kind!=='weighted_panels');return new Response(JSON.stringify(data),{status:response.status,headers:response.headers});};window.withoutCombination=true;}`);
 await click('#custom-curves-reload');
 await check('reloading the library asks before the unbuilt ingredients are given up',"!document.querySelector('#custom-curves-page-prompt').hidden");
 await click('#custom-curves-page-prompt button:not(.secondary)');
 await check('a catalog without combining drops the unbuilt ingredients and Combine curves',"document.querySelector('#curve-blend').hidden&&document.querySelector('.curve-blend-weight').value===''&&!document.querySelector('#custom-curves-open-combine')&&!document.querySelector('#custom-curves-preview').disabled");
 await evaluate('window.withoutCombination=false');
 await persona('viewer');await click('#nav-custom-curves');
 await check('identity changes clear ingredient choices and keep authoring controls read-only',"document.querySelectorAll('.curve-blend-row').length===1&&document.querySelector('.curve-blend-weight').value===''&&document.querySelector('#curve-blend-build').disabled");
}
