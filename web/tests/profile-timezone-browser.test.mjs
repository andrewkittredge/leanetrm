import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

const browser = { skip: !browserAvailable, timeout: browserTestTimeout };
test(
  "changing the profile zone keeps selected timestamp filters and exports aligned with the visible rows",
  browser,
  () =>
    withBrowserPage('<div id="table"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {renderRegularTable}=await import('/regular-table.js'),{userTime,refreshUserTimes}=await import('/user-time-display.js');
  const host=document.querySelector('#table'),view=renderRegularTable(host,'synthetic-times','scope',['Recorded','Amount'],[['2026-11-01T06:30:00Z','1'],['2026-11-01T07:30:00Z','2']].map(([at,amount])=>[userTime(at,'America/Chicago'),amount]),[1],()=>false);
  const filter=host.querySelector('select');filter.value='1';filter.dispatchEvent(new Event('change'));
  refreshUserTimes(document,'Asia/Tokyo');return {rows:view.visibleRows(),filter:filter.selectedOptions[0].textContent,count:host.querySelector('.table-row-count').textContent};
 })()`);
      assert.deepEqual(result.rows, [["Nov 1, 2026, 4:30 PM GMT+9", "2"]]);
      assert.equal(result.filter, "Nov 1, 2026, 4:30 PM GMT+9");
      assert.equal(result.count, "1 of 2 rows");
    }),
);

test(
  "bilateral effective-time entry resolves the profile wall clock before recording the exact instant",
  browser,
  () =>
    withBrowserPage('<div id="bilateral-desk"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupBilateralDesk}=await import('/bilateral-desk.js');let last=Promise.resolve();const requests=[];
  const party={id:'party',name:'Synthetic party',revision:1},directory={entities:[party],parties:[party],products:['gas'],agreements:[],clearances:[],trades:[],working:true,canCredit:true};
  const widget=setupBilateralDesk({zone:()=>'America/Chicago',busy:()=>false,source:()=>'snapshot',act:work=>last=work(),api:async(path,body)=>{requests.push({path,body});if(path==='desk/directory')return directory;if(path==='time/inspect')return {candidates:[{instant:'2026-07-01T19:15:00Z',offset:'-05:00'}]};if(path==='desk/credit')return {revision:1};throw Error(path);}});
  await widget.load();[...document.querySelectorAll('button')].find(b=>b.textContent==='Record credit decision').click();
  const input=document.querySelector('input[type=datetime-local]');input.value='2026-07-01T14:15:00';input.dispatchEvent(new Event('input',{bubbles:true}));
  document.querySelector('textarea').value='Synthetic credit decision';document.querySelector('form').requestSubmit();await last;
  return {requests,label:input.parentElement.textContent};
 })()`);
      assert.deepEqual(
        result.requests.find((r) => r.path === "time/inspect").body,
        { localTime: "2026-07-01T14:15", timeZone: "America/Chicago" },
      );
      assert.equal(
        result.requests.find((r) => r.path === "desk/credit").body.record
          .effectiveAt,
        "2026-07-01T19:15:00Z",
      );
      assert.match(result.label, /Effective time · America\/Chicago/);
    }),
);
test(
  "saved Side instants refresh across a date boundary while payment dates and source text stay unchanged",
  browser,
  () =>
    withBrowserPage('<div id="sides"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {renderInstrumentSides}=await import('/instrument-sides.js');
  const {refreshUserTimes,valueDate}=await import('/user-time-display.js');
  const host=document.querySelector('#sides'),stamp='2026-01-01T00:30:00.1234567Z';
  renderInstrumentSides(host,[{instrumentId:'instrument',bindingId:'binding',label:'Synthetic instrument',sides:[{slot:0,sideId:'side',label:'Synthetic Side',roleLabel:'Delivery',directionLabel:'Receive',overviewSections:[{label:'Terms',values:[{label:'Delivery ends',value:stamp,kind:'instant'},{label:'Contractual date',value:'2026-01-01'},{label:'Evidence',value:stamp}]}]}]}],{zone:'America/Chicago',retained:true});
  const cash=document.createElement('p');cash.append(valueDate('2026-02-01T00:00:00Z','UtcPaymentDay','America/Chicago'));host.append(cash);
  const original=host.textContent;refreshUserTimes(document,'Asia/Tokyo');
  let refused=false;try{valueDate(stamp,undefined,'Asia/Tokyo');}catch{refused=true;}
  return {original,changed:host.textContent,wire:host.querySelector('time').dateTime,refused};
 })()`);
      assert.match(result.original, /2025-12-31 18:30:00\.1234567 UTC-06:00/);
      assert.match(result.changed, /2026-01-01 09:30:00\.1234567 UTC\+09:00/);
      for (const text of [result.original, result.changed]) {
        assert.match(text, /Contractual date2026-01-01/);
        assert.match(text, /Evidence2026-01-01T00:30:00\.1234567Z/);
        assert.match(text, /Feb 1, 2026/);
      }
      assert.equal(result.wire, "2026-01-01T00:30:00.1234567Z");
      assert.ok(result.refused);
    }),
);
test(
  "agreement and confirmation history uses the profile zone while expiration dates stay dates",
  browser,
  () =>
    withBrowserPage('<div id="bilateral-desk"></div>', async (evaluate) => {
      const shown = await evaluate(`(async()=>{
  const {setupBilateralDesk}=await import('/bilateral-desk.js');
  const party={id:'party',name:'Synthetic party',revision:1};
  const d={entities:[party],parties:[party],products:['gas'],agreements:[{id:'a',name:'Synthetic agreement',revision:1,products:['gas'],status:'executed',effective_at:'2026-01-01T00:30:00Z',valid_to:'2026-02-01',legal_entity_id:'party',counterparty_id:'party',filename:null}],clearances:[],trades:[{trade_id:'trade',revision:1,product:'gas',agreement_id:'a',confirmations:[{status:'matched',reference:'Synthetic confirmation',effective_at:'2026-11-01T06:30:00Z'},{status:'matched',reference:'Synthetic correction',effective_at:'2026-11-01T07:30:00Z'}]}],working:false};
  const widget=setupBilateralDesk({api:async()=>{window.reads=(window.reads??0)+1;return d;},act:work=>work(),source:()=>'snapshot',busy:()=>false,zone:()=>'America/Chicago'});
  await widget.load();return document.getElementById('bilateral-desk').textContent;
 })()`);
      assert.match(shown, /Dec 31, 2025, 6:30 PM CST/);
      assert.match(shown, /Nov 1, 2026, 1:30 AM CDT/);
      assert.match(shown, /Nov 1, 2026, 1:30 AM CST/);
      assert.match(shown, /2026-02-01/);
      assert.doesNotMatch(shown, /Recorded UTC|Effective UTC|T0[67]:30:00Z/);
      const changed = await evaluate(`(async()=>{
  const {refreshUserTimes}=await import('/user-time-display.js');refreshUserTimes(document,'Asia/Tokyo');
  const root=document.querySelector('#bilateral-desk'),search=root.querySelector('input[type=search]');search.value='9:30';search.dispatchEvent(new Event('input'));
  return {text:root.textContent,visible:root.querySelector('.table-row-count').textContent,reads,wire:root.querySelector('time').dateTime};
 })()`);
      assert.match(changed.text, /Jan 1, 2026, 9:30 AM GMT\+9/);
      assert.doesNotMatch(
        changed.text,
        /Dec 31, 2025, 6:30 PM CST/,
        "filter choices refresh with their cells",
      );
      assert.equal(changed.visible, "1 of 1 rows");
      assert.equal(changed.reads, 1);
      assert.equal(changed.wire, "2026-01-01T00:30:00Z");
    }),
);

test(
  "operating policy history renders instants in the selected zone",
  browser,
  () =>
    withBrowserPage('<div id="policy"></div>', async (evaluate) => {
      const shown = await evaluate(`(async()=>{
  const {setupOperatingPolicy}=await import('/operating-policies.js');
  const revision={version:1,revisionId:'revision',recordedAt:'2026-01-01T00:30:00.1234567Z',origin:'configured',values:{limit:2}};
  const widget=setupOperatingPolicy(document.querySelector('#policy'),'access',{api:async()=>({policies:[{kind:'access',fields:[{key:'limit',label:'Synthetic limit',min:1,max:3}],current:revision,history:[revision]}]}),act:work=>work(),identity:()=>'synthetic',can:()=>true,busy:()=>false,zone:()=>'America/Chicago'});
  await widget.load();return document.querySelector('#policy').textContent;
 })()`);
      assert.match(
        shown,
        /2025-12-31 18:30:00\.1234567 UTC-06:00 · America\/Chicago/,
      );
      assert.doesNotMatch(shown, /2026-01-01T00:30:00/);
      const changed = await evaluate(
        `(async()=>{const {refreshUserTimes}=await import('/user-time-display.js');const input=document.querySelector('input');input.value='3';refreshUserTimes(document,'Asia/Tokyo');return {text:document.querySelector('#policy').textContent,value:input.value};})()`,
      );
      assert.match(
        changed.text,
        /2026-01-01 09:30:00\.1234567 UTC\+09:00 · Asia\/Tokyo/,
      );
      assert.equal(changed.value, "3");
    }),
);
