import test from "node:test";
import assert from "node:assert/strict";
import { writeFile } from "node:fs/promises";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "publication and contract terms editors retain exact references, server results and uncertain requests",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main style="width:1000px"><section id="publications"></section><section id="terms"></section><section id="session"></section></main>',
      async (evaluate, command) => {
        const waitFor = async (expression) => {
          for (let i = 0; i < 100; i++) {
            if (await evaluate(expression)) return;
            await new Promise((r) => setTimeout(r, 20));
          }
          assert.fail("Browser condition: " + expression);
        };
        const screenshot = async (selector, path) => {
          if (!path) return;
          await evaluate(
            `document.querySelector(${JSON.stringify(selector)}).scrollIntoView({block:'start'})`,
          );
          await evaluate(
            "new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))",
          );
          const clip = await evaluate(
            `(()=>{const r=document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect();return{x:r.x+scrollX,y:r.y+scrollY,width:r.width,height:r.height,scale:1};})()`,
          );
          const shot = await command("Page.captureScreenshot", {
            format: "png",
            captureBeyondViewport: true,
            clip,
          });
          await writeFile(path, Buffer.from(shot.data, "base64"));
        };
        await command("Emulation.setDeviceMetricsOverride", {
          width: 1100,
          height: 1000,
          deviceScaleFactor: 1,
          mobile: false,
        });
        for (
          let i = 0;
          i < 100 && !(await evaluate('!!document.querySelector("#terms")'));
          i++
        )
          await new Promise((r) => setTimeout(r, 20));
        await evaluate(`(async()=>{
   const {setupPricePublications}=await import('/price-publications-view.js'),{setupContractPriceTerms}=await import('/contract-price-terms-view.js');
   const revision={catalogId:'exact-catalog',revisionId:'exact-reference-revision'},ref=code=>({revision,code});
   const gasIndex={key:ref('gas-hub'),commodity:ref('natural_gas'),location:ref('hub'),quote:ref('usd-mmbtu'),unit:{id:'mmbtu'},name:'Synthetic gas hub'};
   const powerIndex={key:ref('power-hub'),commodity:ref('power'),location:ref('hub'),quote:ref('usd-mwh'),unit:{id:'mwh'},name:'Synthetic power hub'};
   const alternateGasIndex={...gasIndex,quote:ref('usd-mmbtu-alternate'),name:'Synthetic gas hub alternate'};
   window.publicationCatalog={catalogId:'exact-catalog',references:revision,canEdit:true,canIngest:true,publishers:[{key:{catalogId:'exact-catalog',id:'publisher',version:1},name:'Synthetic publisher'}],publications:[],commodities:[{reference:ref('natural_gas'),name:'Natural gas'},{reference:ref('power'),name:'Power'}],indices:[gasIndex,alternateGasIndex,powerIndex],calendars:[{reference:ref('publication-calendar'),name:'Synthetic calendar'}],clocks:[{reference:ref('market-clock'),name:'Synthetic clock'}],sources:[],implementations:['gas_monthly_explicit_v1','power_placeholder_v1']};
   window.defaultTerms={settlement:'derived_inputs_v1',observationRule:'single_assessment_v1',pendingPolicy:'require_final_v1'};
   window.termsCatalog={snapshotId:'close',canWrite:true,curves:[{id:'curve',version:3,generation:7,state:'draft',code:'synthetic',name:'Synthetic curve',sources:[{nodeId:'source',curveCode:'gas',commodity:'natural_gas',quote:'usd-mmbtu',contracts:[{id:'jan',label:'January',deliveryFrom:'2027-01-01',deliveryTo:'2027-02-01',expiry:'2026-12-29',kind:'month'},{id:'feb',label:'February',deliveryFrom:'2027-02-01',deliveryTo:'2027-03-01',expiry:'2027-01-27',kind:'month'}],mapping:'same_delivery_period_v1',terms:{default:defaultTerms,replacements:[]}}]}],publications:[{id:'gas-publication',version:2,name:'Synthetic gas publication',implementation:'gas_monthly_explicit_v1',indices:[{code:'gas-hub',commodity:'natural_gas',quote:'usd-mmbtu',symbol:'GAS',statistic:'index'},{code:'wrong-quote',commodity:'natural_gas',quote:'cad-gj',symbol:'CAD',statistic:'index'}]},{id:'power-publication',version:1,name:'Synthetic power publication',implementation:'power_placeholder_v1',indices:[{code:'power-hub',commodity:'power',quote:'usd-mwh',symbol:'PWR',statistic:'index'}]}],mappingRules:['same_delivery_period_v1','explicit_contracts_v1'],settlementSources:['exchange_final_v1','published_index_v1','derived_inputs_v1'],observationRules:['single_assessment_v1'],pendingPolicies:['require_final_v1']};
   window.requests=[];window.failures=[];window.running=Promise.resolve();window.dropPublication=true;window.dropOccurrence=true;window.snapshot='close';window.actor='editor';
   window.api=async(path,body)=>{requests.push({path,body:structuredClone(body)});if(path==='time/inspect'){if(body.timeZone!=='America/Chicago')throw Error('Unexpected profile timezone');const instants={'2026-12-28T06:00':'2026-12-28T12:00:00Z','2026-12-30T16:00':'2026-12-30T22:00:00Z','2027-01-04T12:00':'2027-01-04T18:00:00Z','2020-12-18T10:00':'2020-12-18T16:00:00Z'};const instant=instants[body.localTime];if(!instant)throw Error('Unexpected local time '+body.localTime);return {candidates:[{instant,offset:'-06:00'}]};}if(path.startsWith('price-publications?'))return structuredClone(publicationCatalog);if(path.startsWith('contract-price-terms?'))return structuredClone(termsCatalog);
    if(path==='price-publications/preview')return {coveredPeriods:body.occurrence.periods,expectedReleaseAt:body.occurrence.expectedReleaseAt,receipt:'SERVER_PUBLICATION_CHECK'};
    if(path==='price-publications/save'){if(!publicationCatalog.publications.some(p=>p.key.id===body.definition.key.id&&p.key.version===body.definition.key.version))publicationCatalog.publications.push(body.definition);if(dropPublication){dropPublication=false;throw Error('Synthetic lost response');}return body.definition;}
    if(path==='price-publications/occurrences/save'){publicationCatalog.occurrences=[{id:body.id,occurrence:body.occurrence}];if(dropOccurrence){dropOccurrence=false;throw Error('Synthetic lost occurrence response');}return {id:body.id,occurrence:body.occurrence};}
    if(path==='contract-price-terms/preview')return {mappings:[{targetFrom:'2027-01-01',targetTo:'2027-02-01',sourceFrom:'2027-02-01',sourceTo:'2027-03-01',expiry:'2027-01-27T18:30:00Z',fixingAt:'2027-01-27T18:30:00Z',expectedPublicationAt:'2027-02-01T18:00:00Z',settlement:'published_index_v1',index:'gas-hub'}],preview:{columns:['State','Price'],rows:[['pending_publication',null]]}};
    if(path==='contract-price-terms/save'){if(window.termsReceipt?.requestId===body.requestId)return structuredClone(termsReceipt.value);const c=termsCatalog.curves[0],s=c.sources[0],t=body.terms;c.generation++;s.mapping=t.mapping;s.mappings=t.mappings;const terms={settlement:t.settlement,publication:t.publicationId?{id:t.publicationId,version:t.publicationVersion}:null,index:t.index?{code:t.index}:null,observationRule:t.observationRule,pendingPolicy:t.pendingPolicy,projectionPolicy:t.projectionPolicy};if(t.scope==='curve')s.terms.default=terms;else s.terms.replacements=[{contract:{id:t.contractId},terms}];const receipt={id:c.id,version:c.version,generation:c.generation,definition:{nodes:[{id:s.nodeId,contractTerms:{...s.terms,mappings:(s.mappings??[]).map(m=>({target:{id:m.targetContractId},source:{id:m.sourceContractId}}))}}]}};window.termsReceipt={requestId:body.requestId,value:receipt};return {...receipt,...(window.wrongTermsIdentity?{id:'another-curve'}:{})};}throw Error('Unexpected API '+path);};
   window.options={zone:()=> 'America/Chicago',api,act:work=>{running=work().catch(e=>failures.push(String(e)));return running;},busy:()=>false,identity:()=>actor,snapshot:()=>snapshot,historical:()=>false};
   window.publications=setupPricePublications(document.querySelector('#publications'),options);window.terms=setupContractPriceTerms(document.querySelector('#terms'),options);
   window.set=(selector,value)=>{const c=document.querySelector(selector);c.value=value;c.dispatchEvent(new Event('change',{bubbles:true}));};
   window.openPublication=async(scope,value)=>{for(let i=0;i<100;i++){const n=[...document.querySelectorAll(scope+' [data-publication-key]')].find(n=>n.dataset.publicationKey===value);if(n){n.click();await new Promise(r=>setTimeout(r,0));return;}await new Promise(r=>setTimeout(r,20));}throw Error('Missing visible publication '+value);};
   await publications.load();await terms.load({curveId:'curve',version:3,nodeId:'source'});
  })()`);
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-library').tagName",
          ),
          "FIELDSET",
          "publications are visible in a pageable list, without a dropdown",
        );
        assert.equal(
          await evaluate(
            "!!document.querySelector('#price-publications-library .table-search')",
          ),
          true,
          "the publication library reuses the blotter table search",
        );
        await evaluate(
          `(()=>{set('#price-publications-name','Synthetic monthly publication');set('#price-publications-publisher','publisher:1');set('#price-publications-implementation','gas_monthly_explicit_v1');set('#price-publications-calendar','publication-calendar');set('#price-publications-clock','market-clock');document.querySelector('#price-publications-commodities input[value=natural_gas]').click();document.querySelector('[data-index=gas-hub][data-quote=usd-mmbtu]').click();document.querySelector('[data-index=gas-hub][data-quote=usd-mmbtu-alternate]').click();set('[aria-label="Synthetic gas hub alternate vendor symbol"]','GAS');set('[aria-label="Synthetic gas hub alternate statistic"]','index');})()`,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-index=gas-hub][data-quote=usd-mmbtu]').checked",
          ),
          false,
          "selecting another quote preserves one exact member per index",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-index=power-hub]').closest('tr').hidden",
          ),
          true,
        );
        await evaluate(
          `(()=>{set('#price-publications-assessment-date','2027-01-01');set('#price-publications-assessment-from','2026-12-28T06:00:00');set('#price-publications-assessment-to','2026-12-30T16:00:00');set('#price-publications-release','2027-01-04T12:00:00');set('[data-period=from]','2027-01-01');set('[data-period=to]','2027-02-01');document.querySelector('#price-publications-preview').click();return running;})()`,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-preview-result').textContent.includes('SERVER_PUBLICATION_CHECK')",
          ),
          true,
        );
        assert.deepEqual(
          await evaluate(
            "requests.find(r=>r.path==='price-publications/preview').body.definition.indices[0].key",
          ),
          {
            revision: {
              catalogId: "exact-catalog",
              revisionId: "exact-reference-revision",
            },
            code: "gas-hub",
          },
        );
        assert.equal(
          await evaluate(
            "requests.find(r=>r.path==='price-publications/preview').body.definition.indices[0].quote.code",
          ),
          "usd-mmbtu-alternate",
          "a selected compatible quote is retained, not replaced by the first matching index",
        );
        await screenshot(
          "#publications",
          process.env.PRICE_PUBLICATIONS_SCREENSHOT,
        );
        await evaluate(
          "document.querySelector('#price-publications-form').requestSubmit();running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#publications .price-authoring-receipt').hidden",
          ),
          false,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-name').matches(':disabled')",
          ),
          true,
          "unconfirmed save blocks edits",
        );
        await evaluate(
          "[...document.querySelectorAll('#publications .price-authoring-receipt button')].find(b=>b.textContent==='Retry original save').click();running",
        );
        const publicationWrites = await evaluate(
          "requests.filter(r=>r.path==='price-publications/save').map(r=>r.body)",
        );
        assert.equal(publicationWrites.length, 2);
        assert.deepEqual(
          publicationWrites[1],
          publicationWrites[0],
          "retry retains the exact operation id, definition and assessment-independent payload",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#publications .price-authoring-receipt').hidden",
          ),
          true,
        );
        await evaluate(
          "document.querySelector('#price-publications-save-occurrence').click();running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-occurrence .price-authoring-receipt').hidden",
          ),
          false,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#publications > .price-authoring-receipt').hidden",
          ),
          true,
          "definition and occurrence receipts stay independent",
        );
        await evaluate(
          "[...document.querySelectorAll('#price-publications-occurrence .price-authoring-receipt button')].find(b=>b.textContent==='Retry original save').click();running",
        );
        const occurrenceWrites = await evaluate(
          "requests.filter(r=>r.path==='price-publications/occurrences/save').map(r=>r.body)",
        );
        assert.equal(occurrenceWrites.length, 2);
        assert.deepEqual(occurrenceWrites[1], occurrenceWrites[0]);
        assert.deepEqual(
          occurrenceWrites[0].occurrence.publication,
          publicationWrites[0].definition.key,
          "an occurrence uses the saved version, without inventing a next version",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-occurrences').textContent.includes('Jan 4, 2027, 12:00 PM CST')",
          ),
          true,
        );
        await evaluate(
          "set('#price-publications-name','Synthetic monthly publication revised');document.querySelector('#price-publications-form').requestSubmit();running",
        );
        assert.equal(
          await evaluate(
            "requests.filter(r=>r.path==='price-publications/save').at(-1).body.definition.key.version",
          ),
          2,
        );
        assert.equal(
          await evaluate(
            "requests.filter(r=>r.path==='price-publications/save').at(-1).body.expectedVersion",
          ),
          1,
        );
        await evaluate(
          "set('#contract-terms-settlement','published_index_v1');set('#contract-terms-publication','gas-publication:2');set('#contract-terms-index','gas-hub');set('#contract-terms-mapping','explicit_contracts_v1');document.querySelector('#contract-terms-add-map').click();set('[data-mapping=target]','jan');set('[data-mapping=source]','feb')",
        );
        await evaluate(
          "document.querySelector('#contract-terms-add-map').click();set('#contract-terms-mappings > :nth-child(2) [data-mapping=target]','feb');set('#contract-terms-mappings > :nth-child(2) [data-mapping=source]','feb');document.querySelector('#contract-terms-preview').click();running",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelector('#contract-terms-publication').options].map(o=>o.value)",
          ),
          ["", "gas-publication:2"],
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelector('#contract-terms-index').options].map(o=>o.value)",
          ),
          ["", "gas-hub"],
        );
        const termsPreview = await evaluate(
          "requests.filter(r=>r.path==='contract-price-terms/preview').at(-1).body",
        );
        assert.equal(termsPreview.curveId, "curve");
        assert.equal(termsPreview.version, 3);
        assert.equal(termsPreview.terms.publicationVersion, 2);
        assert.deepEqual(termsPreview.terms.mappings, [
          { targetContractId: "jan", sourceContractId: "feb" },
          { targetContractId: "feb", sourceContractId: "feb" },
        ]);
        assert.equal(
          await evaluate(
            "document.querySelector('#contract-terms-preview-result').textContent.includes('Feb 1, 2027, 12:00 PM CST')",
          ),
          true,
          "the server supplies the release date independently of expiry",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#contract-terms-preview-result').textContent.includes('Unavailable')",
          ),
          true,
          "missing server prices are shown as unavailable",
        );
        await screenshot("#terms", process.env.CONTRACT_TERMS_SCREENSHOT);
        await evaluate(
          "window.wrongTermsIdentity=true;document.querySelector('#contract-terms-form').requestSubmit();running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#terms .price-authoring-receipt').hidden",
          ),
          false,
          "another curve cannot acknowledge identical contract IDs and terms",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#contract-terms-save').matches(':disabled')",
          ),
          true,
        );
        await evaluate(
          "window.wrongTermsIdentity=false;[...document.querySelectorAll('#terms .price-authoring-receipt button')].find(b=>b.textContent==='Retry original save').click();running",
        );
        const termsWrites = await evaluate(
          "requests.filter(r=>r.path==='contract-price-terms/save').map(r=>r.body)",
        );
        assert.equal(termsWrites.length, 2);
        assert.deepEqual(termsWrites[1], termsWrites[0]);
        assert.equal("marketRevisionId" in termsWrites[0], false);
        assert.equal(
          await evaluate(
            "document.querySelector('#terms .price-authoring-receipt').hidden",
          ),
          true,
        );
        assert.equal(await evaluate("failures.length"), 3);
        await evaluate("failures.pop()");
        assert.equal(
          await evaluate(
            "requests.filter(r=>r.path==='contract-price-terms/save').at(-1).body.generation",
          ),
          7,
        );
        await evaluate(
          "set('#contract-terms-settlement','derived_inputs_v1');set('#contract-terms-source','')",
        );
        assert.equal(
          await evaluate("document.querySelector('#terms-prompt').hidden"),
          false,
          "changing source asks before discarding terms",
        );
        await evaluate(
          "document.querySelector('#terms-prompt button.secondary').click();new Promise(r=>setTimeout(r,0))",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#contract-terms-source').value",
          ),
          "source",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#contract-terms-settlement').value",
          ),
          "derived_inputs_v1",
        );
        await evaluate("set('#contract-terms-scope','contract')");
        assert.equal(
          await evaluate("document.querySelector('#terms-prompt').hidden"),
          false,
          "changing scope also protects unsettled edits",
        );
        await evaluate(
          "document.querySelector('#terms-prompt button.secondary').click();new Promise(r=>setTimeout(r,0))",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#contract-terms-scope').value",
          ),
          "curve",
        );
        await evaluate(
          "set('#contract-terms-scope','contract');document.querySelector('#terms-prompt button:not(.secondary)').click();new Promise(r=>setTimeout(r,0))",
        );
        await evaluate(
          "set('#contract-terms-contract','jan');new Promise(r=>setTimeout(r,0))",
        );
        await evaluate(
          "set('#contract-terms-settlement','published_index_v1');set('#contract-terms-publication','gas-publication:2');set('#contract-terms-index','gas-hub');set('#contract-terms-observation','single_assessment_v1');set('#contract-terms-pending','require_final_v1');document.querySelector('#contract-terms-form').requestSubmit();running",
        );
        assert.equal(
          await evaluate(
            "requests.filter(r=>r.path==='contract-price-terms/save').at(-1).body.terms.scope",
          ),
          "contract",
        );
        assert.equal(
          await evaluate(
            "requests.filter(r=>r.path==='contract-price-terms/save').at(-1).body.terms.contractId",
          ),
          "jan",
        );
        assert.deepEqual(
          await evaluate(
            "requests.filter(r=>r.path==='contract-price-terms/save').at(-1).body.terms.mappings",
          ),
          [{ targetContractId: "jan", sourceContractId: "feb" }],
          "an exact-contract exception sends only its own date mapping",
        );
        assert.equal(
          await evaluate(
            "requests.filter(r=>r.path==='contract-price-terms/save').at(-1).body.generation",
          ),
          8,
        );
        assert.deepEqual(await evaluate("failures"), [
          "Error: Synthetic lost response",
          "Error: Synthetic lost occurrence response",
        ]);
        await evaluate(
          `(async()=>{const {authoringSession}=await import('/price-authoring-ui.js');window.savedCallbacks=0;window.retainedSession=authoringSession(document.querySelector('#session'),{...options,api:()=>new Promise(resolve=>window.completeSave=resolve)},'synthetic-session');retainedSession.saved(async()=>{savedCallbacks++;});retainedSession.mark();window.waitingSave=retainedSession.save({exact:'original'},'Synthetic');retainedSession.reset();retainedSession.mark();completeSave({ok:true});await waitingSave;})()`,
        );
        assert.equal(
          await evaluate("retainedSession.unsaved()"),
          true,
          "late completion cannot clean edits made in the new context",
        );
        assert.equal(
          await evaluate("savedCallbacks"),
          0,
          "late completion cannot reload over the new context",
        );
        assert.equal(
          await evaluate("retainedSession.blocked()"),
          false,
          "same-actor receipt still reconciles after context changes",
        );
        await evaluate(
          `(async()=>{window.confirmedReceipts=0;retainedSession.validateReceipt(value=>value?.receipt==='expected');retainedSession.saved(async()=>{confirmedReceipts++;});window.malformedSave=retainedSession.save({exact:'receipt-test'},'Receipt check').catch(error=>String(error));completeSave({receipt:'wrong'});await malformedSave;})()`,
        );
        assert.equal(
          await evaluate("retainedSession.blocked()"),
          true,
          "a malformed success cannot discard the original request",
        );
        assert.equal(
          await evaluate("confirmedReceipts"),
          0,
          "a mismatched receipt cannot report a confirmed save",
        );
        await evaluate(
          "document.querySelector('#session .price-authoring-receipt button').click();completeSave({receipt:'expected'});running",
        );
        assert.equal(
          await evaluate("retainedSession.blocked()"),
          false,
          "the exact retry can reconcile a valid receipt",
        );
        assert.equal(await evaluate("confirmedReceipts"), 1);
        await evaluate(
          `(async()=>{const {authoringSession}=await import('/price-authoring-ui.js');const host=document.createElement('section');host.id='refusal-session';document.body.append(host);window.authoringRefusalCode='publication_occurrence_ambiguity';window.refusedSession=authoringSession(host,{...options,api:async()=>{throw Object.assign(Error('Ambiguous publication schedule'),{code:window.authoringRefusalCode});}},'contract-price-terms/save');refusedSession.mark();await refusedSession.save({exact:'rejected'},'Refused terms').catch(()=>{});})()`,
        );
        assert.equal(
          await evaluate("refusedSession.blocked()"),
          false,
          "an ambiguous occurrence is a confirmed validation refusal",
        );
        assert.equal(
          await evaluate("refusedSession.unsaved()"),
          true,
          "a refused save preserves editable terms",
        );
        for (const code of ["request_format", "request_too_large"]) {
          await evaluate(
            `(async()=>{window.authoringRefusalCode=${JSON.stringify(code)};await refusedSession.save({exact:'pre-handler-refusal'},'Refused terms').catch(()=>{});})()`,
          );
          assert.equal(
            await evaluate("refusedSession.blocked()"),
            false,
            code + " is a confirmed refusal before the operation runs",
          );
        }
        await evaluate(`(async()=>{
   const {setupPowerPublicationPreview}=await import('/power-publication-preview.js');
   const host=document.createElement('section');host.id='capture-preview';document.body.append(host);
   window.captureSelection={key:{catalogId:'catalog',id:'publication',version:1},implementation:'power_placeholder_v1',indices:[{key:{revision:{catalogId:'refs',revisionId:'v1'},code:'power-index'}}]};
   window.captureRequests=[];window.captureHistorical=false;window.captureClean=true;window.captureSnapshot='snapshot-1';
   window.captureView=setupPowerPublicationPreview(host,{...options,snapshot:()=>{if(captureHistorical)throw Error('Apply the changed context first.');return captureSnapshot;},historical:()=>captureHistorical,api:async(path,body)=>{captureRequests.push({path,body});if(path==='time/inspect'){if(body.timeZone!=='America/Chicago')throw Error('Unexpected profile timezone');const instants={'2026-12-28T06:00':'2026-12-28T12:00:00Z','2026-12-30T16:00':'2026-12-30T22:00:00Z','2027-01-04T12:00':'2027-01-04T18:00:00Z','2020-12-18T10:00':'2020-12-18T16:00:00Z'};const instant=instants[body.localTime];if(!instant)throw Error('Unexpected local time '+body.localTime);return {candidates:[{instant,offset:'-06:00'}]};}if(path==='power-imports')return {sources:[{id:'source',name:'Captured DA source',provider:'PJM',market:'DA',minutes:60}]};if(path.startsWith('price-publications/power/products?'))return {products:[{code:'pjm',name:'PJM',version:1}],blocks:[{code:'peak',name:'On-peak'},{code:'off',name:'Off-peak'}],averaging:[{code:'duration_weighted_price_mean_v1',name:'Native-hour mean'}]};return await new Promise(resolve=>window.resolveCapture=resolve);}},()=>captureClean?captureSelection:undefined);
   captureView.reset();
  })()`);
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-check').matches(':disabled')",
          ),
          false,
        );
        await evaluate(
          "document.querySelector('#capture-preview #power-publication-load-sources').click();running",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelector('#capture-preview #power-publication-market').options].map(o=>o.value)",
          ),
          ["", "DA", "RT"],
        );
        await evaluate(
          "set('#capture-preview #power-publication-index','power-index');set('#capture-preview #power-publication-source','source');set('#capture-preview #power-publication-market','DA');set('#capture-preview #power-publication-from','2020-12-18');set('#capture-preview #power-publication-through','2020-12-18');set('#capture-preview #power-publication-known','2020-12-18T10:00:00');document.querySelector('#capture-preview #power-publication-check').click();",
        );
        const captureRequest = await evaluate("captureRequests.at(-1)");
        assert.equal(captureRequest.path, "price-publications/power/preview");
        assert.deepEqual(captureRequest.body, {
          snapshotId: "snapshot-1",
          publication: { catalogId: "catalog", id: "publication", version: 1 },
          indexCode: "power-index",
          sourceId: "source",
          market: "DA",
          fromDate: "2020-12-18",
          throughDate: "2020-12-18",
          knownAt: "2020-12-18T16:00:00Z",
        });
        await evaluate(
          "window.captureResponse={publication:captureSelection.key,index:captureSelection.indices[0].key,source:{id:'source'},market:'DA',fromDate:'2020-12-18',throughDate:'2020-12-18',knownAt:'2020-12-18T16:00:00+00:00',contextId:'knowledge',publicationStatus:'collected',contractuallyFinal:false,bindingSaved:false,expectedIntervals:24,missingIntervals:24,complete:false,rows:[]};resolveCapture(captureResponse);running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent.includes('24 missing')",
          ),
          true,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent.includes('not qualified final settlements')",
          ),
          true,
        );
        for (const change of [
          { fromDate: "2020-12-17" },
          { throughDate: "2020-12-19" },
          { knownAt: "2020-12-18T16:00:00.000001Z" },
          {
            index: {
              code: "power-index",
              revision: { catalogId: "other", revisionId: "v1" },
            },
          },
        ]) {
          await evaluate(
            `(async()=>{document.querySelector('#capture-preview #power-publication-check').click();await new Promise(r=>setTimeout(r,0));resolveCapture({...captureResponse,...${JSON.stringify(change)}});await running;})()`,
          );
          assert.equal(
            await evaluate(
              "document.querySelector('#capture-preview #power-publication-result').textContent",
            ),
            "",
            "mismatched period, exact cutoff or index revision is refused",
          );
        }
        await evaluate(
          "(async()=>{document.querySelector('#capture-preview #power-publication-check').click();await new Promise(r=>setTimeout(r,0));set('#capture-preview #power-publication-market','RT');resolveCapture({complete:true,expectedIntervals:24,missingIntervals:0,rows:[]});await running;})()",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent",
          ),
          "",
          "input changes discard stale responses",
        );
        await evaluate(
          "set('#capture-preview #power-publication-market','DA');document.querySelector('#capture-preview #power-publication-load-products').click();running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-product').value",
          ),
          "",
          "no product convention is selected implicitly",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview').textContent.includes('current published product definition')",
          ),
          true,
          "diagnostic does not claim historical product-version replay",
        );
        await evaluate(
          "set('#capture-preview #power-publication-product','pjm:1');set('#capture-preview #power-publication-block','off');set('#capture-preview #power-publication-averaging','duration_weighted_price_mean_v1');document.querySelector('#capture-preview #power-publication-check-product').click()",
        );
        assert.equal(
          await evaluate("captureRequests.at(-1).path"),
          "price-publications/power/product-preview",
        );
        assert.deepEqual(
          await evaluate("captureRequests.at(-1).body.productVersion"),
          1,
        );
        await evaluate(
          "window.productResponse={capture:captureResponse,product:{code:'pjm',version:1},block:'off',averaging:'duration_weighted_price_mean_v1',calendar:{code:'pjm_2020',holidays:[]},expectedIntervals:8,missingIntervals:8,complete:false,state:'incomplete_capture',average:null,formattedAverage:null,days:[{operatingDate:'2020-12-18',expectedIntervals:8,missingIntervals:8,state:'incomplete_capture',formattedAverage:null}]};resolveCapture(productResponse);running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent.includes('not an official monthly exchange fixing')",
          ),
          true,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent.includes('Unavailable')",
          ),
          true,
        );
        for (const change of [
          { product: { code: "pjm", version: 2 } },
          { block: "peak" },
          { averaging: "invented" },
          { capture: { ...captureRequest.body, source: { id: "other" } } },
        ]) {
          await evaluate(
            `(async()=>{document.querySelector('#capture-preview #power-publication-check-product').click();await new Promise(r=>setTimeout(r,0));resolveCapture({...productResponse,...${JSON.stringify(change)}});await running;})()`,
          );
          assert.equal(
            await evaluate(
              "document.querySelector('#capture-preview #power-publication-result').textContent",
            ),
            "",
            "mismatched product, policy or captured context is refused",
          );
        }
        await evaluate(
          "(async()=>{document.querySelector('#capture-preview #power-publication-check-product').click();await new Promise(r=>setTimeout(r,0));set('#capture-preview #power-publication-block','peak');resolveCapture(productResponse);await running;})()",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent",
          ),
          "",
          "product edits discard pending aggregates",
        );
        await evaluate(
          "set('#capture-preview #power-publication-block','peak')",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-result').textContent",
          ),
          "",
          "product edits clear previous aggregates",
        );
        const capturedReads = await evaluate("captureRequests.length");
        await evaluate(
          "captureHistorical=true;captureView.sync();captureView.reset()",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#capture-preview #power-publication-check').matches(':disabled')",
          ),
          true,
        );
        assert.equal(
          await evaluate("captureRequests.length"),
          capturedReads,
          "dirty or historical context reset starts no read and does not request a substitute snapshot",
        );
        await evaluate(
          "captureHistorical=false;captureClean=false;captureView.sync()",
        );
        assert.equal(
          await evaluate("document.querySelector('#capture-preview').hidden"),
          true,
          "unsaved metadata cannot inspect a different saved definition",
        );
        await evaluate(`(async()=>{
   const {setupPricePublications}=await import('/price-publications-view.js');
   const host=document.createElement('section');host.id='paged-publications';document.body.append(host);
   const catalog=structuredClone(publicationCatalog),base=catalog.publications[0];
   catalog.publications=Array.from({length:23},(_,i)=>({...structuredClone(base),key:{...base.key,id:'paged-'+(i+1),version:i+1},publisher:{...base.publisher,name:i%2?'Synthetic publisher South':'Synthetic publisher North'},name:i===0?'Synthetic publication 01 · '+('Long synthetic publication name '.repeat(8)):'Synthetic publication '+String(i+1).padStart(2,'0')}));
   window.pagedCalls=[];window.pagedBusy=false;window.pagedSnapshotUnavailable=false;
   window.pagedSync=()=>{for(const n of host.querySelectorAll('button,input,select,textarea'))n.disabled=pagedBusy;pagedView.sync();};
   window.pagedView=setupPricePublications(host,{...options,snapshot:()=>{if(pagedSnapshotUnavailable)throw Error('No active market context');return snapshot;},busy:()=>pagedBusy,act:work=>{running=(async()=>{pagedBusy=true;pagedSync();try{await work();}finally{pagedBusy=false;pagedSync();}})().catch(e=>failures.push(String(e)));return running;},api:async(path,body)=>{pagedCalls.push({path,body});if(body)throw Error('Paging must not write');return structuredClone(catalog);}});
   await pagedView.load();
  })()`);
        await waitFor(
          "document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row').length===5",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-library .table-row-count').textContent",
          ),
          "23 of 23 rows",
        );
        assert.equal(
          await evaluate(
            "(()=>{const n=document.querySelector('#paged-publications [data-publication-key=\"paged-1:1\"]');return n.textContent.length>100&&n.title===n.textContent;})()",
          ),
          true,
          "a clipped publication name has its full exact name on hover",
        );
        const tableHeight = await evaluate(
          "[...document.querySelectorAll('#paged-publications #price-publications-library, #paged-publications #price-publications-library .table-filters, #paged-publications #price-publications-library .standard-data-grid')].map(n=>[n.className,n.getBoundingClientRect().height])",
        );
        assert.ok(
          tableHeight[0][1] <= 360,
          "the paged table leaves room for the editor: " +
            JSON.stringify(tableHeight),
        );
        assert.equal(
          await evaluate(
            "[...document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row')].every(n=>n.getBoundingClientRect().height<=36)",
          ),
          true,
          "publication rows use the compact blotter density",
        );
        await evaluate(
          "document.querySelector('#paged-publications #price-publications-library [data-page=next]').click()",
        );
        await waitFor(
          "!!document.querySelector('#paged-publications [data-publication-key=\"paged-6:6\"]')",
        );
        await evaluate(
          "document.querySelector('#paged-publications #price-publications-library .table-search').value='publication 21';document.querySelector('#paged-publications #price-publications-library .table-search').dispatchEvent(new Event('input',{bubbles:true}))",
        );
        await waitFor(
          "document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row').length===1",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications [data-publication-key]').dataset.publicationKey",
          ),
          "paged-21:21",
          "search includes rows beyond the current page",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-library .table-row-count').textContent",
          ),
          "1 of 23 rows",
        );
        await evaluate(
          "document.querySelector('#paged-publications #price-publications-library .table-filter-clear').click();document.querySelector('#paged-publications #price-publications-library .column-filter-toggle').click();set('#paged-publications #price-publications-library [aria-label=\"Filter Publisher\"]','1')",
        );
        await waitFor(
          "document.querySelector('#paged-publications #price-publications-library .table-row-count').textContent==='11 of 23 rows'",
        );
        assert.equal(
          await evaluate(
            "[...document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row [tabulator-field=c1]')].every(n=>n.textContent==='Synthetic publisher South')",
          ),
          true,
          "the standard column filter applies across pages",
        );
        assert.equal(
          await evaluate("pagedView.unsaved()"),
          false,
          "table filters are presentation and never dirty the publication",
        );
        await evaluate(
          "document.querySelector('#paged-publications #price-publications-library .table-filter-clear').click();document.querySelector('#paged-publications #price-publications-library .tabulator-col[tabulator-field=c3]').click()",
        );
        await waitFor(
          "document.querySelector('#paged-publications #price-publications-library .tabulator-row [tabulator-field=c3]').textContent==='1'",
        );
        await evaluate(
          "document.querySelector('#paged-publications #price-publications-library .tabulator-col[tabulator-field=c3]').click()",
        );
        await waitFor(
          "document.querySelector('#paged-publications #price-publications-library .tabulator-row [tabulator-field=c3]').textContent==='23'",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row [tabulator-field=c3]')].map(n=>n.textContent)",
          ),
          ["23", "22", "21", "20", "19"],
          "versions sort numerically before paging",
        );
        await evaluate(
          "document.querySelector('#paged-publications [data-publication-key=\"paged-21:21\"]').closest('.tabulator-row').focus();openPublication('#paged-publications','paged-21:21').then(()=>running)",
        );
        await waitFor(
          "document.querySelector('#paged-publications #price-publications-library').dataset.selectedPublication==='paged-21:21'",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-name').value",
          ),
          "Synthetic publication 21",
          "sorting keeps the selected exact source row",
        );
        assert.equal(
          await evaluate(
            "document.activeElement.querySelector('[data-publication-key]')?.dataset.publicationKey",
          ),
          "paged-21:21",
          "opening a row retains keyboard focus through the busy lifecycle",
        );
        await evaluate(
          "document.querySelector('#paged-publications [data-publication-key=\"paged-21:21\"]').closest('.tabulator-row').focus();openPublication('#paged-publications','paged-21:21').then(async()=>{await running;document.querySelector('#paged-publications #price-publications-name').focus();await new Promise(r=>setTimeout(r,70));})",
        );
        assert.equal(
          await evaluate("document.activeElement.id"),
          "price-publications-name",
          "deferred row positioning yields to a later user focus move",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-library [data-page=prev]').disabled",
          ),
          true,
          "the app busy reset preserves native first-page boundaries",
        );
        await evaluate(
          "set('#paged-publications #price-publications-name','Retained unsaved publication');document.querySelector('#paged-publications #price-publications-library .table-search').value='publication 22';document.querySelector('#paged-publications #price-publications-library .table-search').dispatchEvent(new Event('input',{bubbles:true}))",
        );
        await waitFor(
          "document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row').length===1",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-name').value",
          ),
          "Retained unsaved publication",
          "filtering preserves the edited form",
        );
        await evaluate(
          "openPublication('#paged-publications','paged-22:22').then(()=>new Promise(r=>setTimeout(r,0)))",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications-prompt').hidden",
          ),
          false,
          "opening another row still asks before discarding edits",
        );
        await evaluate(
          "document.querySelector('#paged-publications-prompt button.secondary').click();running",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-name').value",
          ),
          "Retained unsaved publication",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-library').dataset.selectedPublication",
          ),
          "paged-21:21",
          "keeping edits retains the prior exact publication",
        );
        await evaluate(
          "openPublication('#paged-publications','paged-22:22').then(()=>new Promise(r=>setTimeout(r,0)))",
        );
        await evaluate(
          "document.querySelector('#paged-publications-prompt button:last-child').click();running",
        );
        await waitFor(
          "document.querySelector('#paged-publications #price-publications-library').dataset.selectedPublication==='paged-22:22'",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-name').value",
          ),
          "Synthetic publication 22",
        );
        await evaluate(
          "document.querySelector('#paged-publications #price-publications-library .table-filter-clear').click();document.querySelector('#paged-publications #price-publications-library .column-filter-toggle').click()",
        );
        await waitFor(
          "document.querySelectorAll('#paged-publications #price-publications-library .tabulator-row').length===5",
        );
        assert.equal(
          await evaluate("pagedCalls.every(r=>r.body===undefined)"),
          true,
          "filtering, sorting and paging create no write requests",
        );
        await screenshot(
          "#paged-publications #price-publications-library",
          process.env.PUBLICATION_LIBRARY_SCREENSHOT,
        );
        await evaluate(
          "document.querySelector('#paged-publications').style.width='320px'",
        );
        assert.equal(
          await evaluate(
            "(()=>{const n=document.querySelector('#paged-publications #price-publications-library');return n.scrollWidth<=n.clientWidth+1;})()",
          ),
          true,
          "the visible publication list fits a narrow container",
        );
        const beforeReset = await evaluate("pagedCalls.length");
        await evaluate("pagedSnapshotUnavailable=true;pagedView.reset()");
        assert.equal(
          await evaluate(
            "document.querySelector('#paged-publications #price-publications-library .standard-data-grid')",
          ),
          null,
          "reset destroys the table without requesting an unavailable snapshot",
        );
        assert.equal(
          await evaluate("pagedCalls.length"),
          beforeReset,
          "reset performs no contextual read",
        );
      },
    );
  },
);

test(
  "publishers are listed first and choosing one lists its publications; each publication lists the indexes it publishes, its own first in its editor, and reference indexes no publication publishes are listed apart",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main style="width:1000px"><section id="publications"></section></main>',
      async (evaluate) => {
        const waitFor = async (expression) => {
          for (let i = 0; i < 100; i++) {
            if (await evaluate(expression)) return;
            await new Promise((r) => setTimeout(r, 20));
          }
          assert.fail("Browser condition: " + expression);
        };
        await evaluate(`(async()=>{
   const {setupPricePublications}=await import('/price-publications-view.js');
   const revision={catalogId:'exact-catalog',revisionId:'exact-reference-revision'},ref=code=>({revision,code});
   const index=(code,commodity,quote,name)=>({key:ref(code),commodity:ref(commodity),location:ref('hub'),quote:ref(quote),unit:{id:'unit'},name});
   const gas=index('gas-hub','natural_gas','usd-mmbtu','Synthetic gas hub'),basis=index('gas-basis','natural_gas','usd-mmbtu','Synthetic gas basis'),spare=index('gas-spare','natural_gas','usd-mmbtu','Synthetic gas spare'),power=index('power-hub','power','usd-mwh','Synthetic power hub');
   const member=(i,symbol)=>({key:i.key,commodity:i.commodity,location:i.location,quote:i.quote,unit:i.unit,symbol,statistic:'final'});
   const publisher={key:{catalogId:'exact-catalog',id:'publisher',version:1},name:'Synthetic publisher'};
   const other={key:{catalogId:'exact-catalog',id:'other-publisher',version:1},name:'Synthetic second publisher'};
   const publication=(id,name,indices,by=publisher)=>({key:{catalogId:'exact-catalog',id,version:1},references:revision,publisher:by,name,commodities:[ref('natural_gas')],indices,calendar:ref('publication-calendar'),clock:ref('market-clock'),implementation:'gas_monthly_explicit_v1'});
   const catalog={catalogId:'exact-catalog',references:revision,canEdit:true,canIngest:true,publishers:[publisher,other],publications:[publication('daily','Synthetic gas daily',[member(gas,'SYN-GAS'),member(basis,'SYN-BASIS')]),publication('weekly','Synthetic gas weekly',[]),publication('second','Synthetic second report',[member(gas,'OTHER-GAS')],other)],
    commodities:[{reference:ref('natural_gas'),name:'Natural gas'},{reference:ref('power'),name:'Power'}],indices:[power,spare,basis,gas],calendars:[{reference:ref('publication-calendar'),name:'Synthetic calendar'}],clocks:[{reference:ref('market-clock'),name:'Synthetic clock'}],sources:[],implementations:['gas_monthly_explicit_v1']};
   window.view=setupPricePublications(document.querySelector('#publications'),{zone:()=> 'UTC',api:async()=>structuredClone(catalog),act:work=>work(),busy:()=>false,identity:()=>'editor',snapshot:()=>'close',historical:()=>false});
   await view.load();
  })()`);
        await waitFor(
          "document.querySelectorAll('#price-publications-library .tabulator-row').length===3&&document.querySelectorAll('#price-publications-publishers .tabulator-row').length===2",
        );
        const cells = (grid) =>
            `[...document.querySelectorAll('${grid} .tabulator-row')].map(r=>[...r.querySelectorAll('.tabulator-cell')].map(c=>c.textContent))`,
          rows = cells("#price-publications-library");
        assert.deepEqual(
          await evaluate(cells("#price-publications-publishers")),
          [
            ["Synthetic publisher", "2", "2"],
            ["Synthetic second publisher", "1", "1"],
          ],
          "each publisher with how many publications it has and how many indexes they publish",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-library legend').textContent",
          ),
          "Publications of every publisher",
        );
        await evaluate(
          "document.querySelectorAll('#price-publications-publishers .tabulator-row')[1].click()",
        );
        await waitFor(
          "document.querySelectorAll('#price-publications-library .tabulator-row').length===1",
        );
        assert.deepEqual(await evaluate(rows), [
          [
            "Synthetic second report",
            "Synthetic second publisher",
            "Synthetic gas hub",
            "1",
          ],
        ]);
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-library legend').textContent",
          ),
          "Publications of Synthetic second publisher",
        );
        await waitFor(
          "document.querySelector('#price-publications-publisher').value==='other-publisher:1'",
        );
        await evaluate(
          "document.querySelectorAll('#price-publications-publishers .tabulator-row')[0].click()",
        );
        await waitFor(
          "document.querySelectorAll('#price-publications-library .tabulator-row').length===2",
        );
        assert.deepEqual(await evaluate(rows), [
          [
            "Synthetic gas daily",
            "Synthetic publisher",
            "Synthetic gas hub, Synthetic gas basis",
            "1",
          ],
          ["Synthetic gas weekly", "Synthetic publisher", "None yet", "1"],
        ]);
        await evaluate(
          "document.querySelectorAll('#price-publications-publishers .tabulator-row')[0].click()",
        );
        await waitFor(
          "document.querySelectorAll('#price-publications-library .tabulator-row').length===3",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelectorAll('#price-publications-unpublished tbody tr')].map(r=>r.cells[0].textContent)",
          ),
          ["Synthetic power hub", "Synthetic gas spare"],
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-unpublished a').getAttribute('href')",
          ),
          "#reference/price_index_definitions/power-hub",
        );
        await evaluate(
          "document.querySelector('#price-publications-library [data-publication-key=\"daily:1\"]').click()",
        );
        await waitFor(
          "document.querySelector('#price-publications-library').dataset.selectedPublication==='daily:1'",
        );
        const offered =
          "[...document.querySelectorAll('#price-publications-indices tbody tr')].filter(r=>!r.hidden).map(r=>[r.querySelector('[data-index]').dataset.index,r.querySelector('[data-index]').checked])";
        assert.deepEqual(
          await evaluate(offered),
          [
            ["gas-basis", true],
            ["gas-hub", true],
            ["gas-spare", false],
          ],
          "the indexes it publishes come first, then those it could",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#price-publications-indices a[href=\"#reference/price_index_definitions/gas-hub\"]').textContent",
          ),
          "Synthetic gas hub",
        );
        assert.match(
          await evaluate(
            "document.querySelector('#price-publications-form').textContent",
          ),
          /Indexes it publishes/,
        );
      },
    );
  },
);
