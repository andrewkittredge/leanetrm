import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  withBrowserPage,
  browserTestTimeout,
} from "./browser-page.mjs";

test(
  "an open option ticket refreshes its clock without changing edits or an uncertain booking",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<div id="host"><div id="option-page"></div></div>',
      async (evaluate) => {
        await evaluate(`(async()=>{
   const {setupOptionTicket}=await import('/futures-option-view.js'),{displayInstant}=await import('/market-view.js');
   const party={id:'synthetic-party',revision:1,code:'synthetic',name:'Synthetic party'};
   const series={definitionRevisionId:'definition-a',series:'synthetic_call',product:'synthetic_option',name:'Synthetic_option',exchange:{code:'synthetic_exchange',name:'Synthetic exchange'},
    commodity:{code:'gas',name:'Gas'},underlyingSeries:'synthetic_future',right:'call',strike:'3',expiryAt:'2026-12-01T20:30:00Z',
    settlementPrice:'0.2',currency:'USD',multiplier:'1000',premiumTick:'0.01',minimumPremium:'0',maximumPremium:'100',exerciseStyle:'American',contraryInstructionsAllowed:false};
   const catalog={options:[series],underlyings:[{definitionRevisionId:'definition-a',series:'synthetic_future',name:'Synthetic future',deliveryFrom:'2026-12-01',deliveryTo:'2027-01-01'}],
    books:[{id:'synthetic-book',name:'Synthetic book',portfolio:'Synthetic portfolio'}],bookingActor:party,legalEntities:[party],counterparties:[party],canBook:true};
   window.optionZone='UTC';window.optionSent=[];
   const api=async(path,body)=>{if(path==='options/catalog')return catalog;optionSent.push(structuredClone(body));throw new TypeError('Synthetic lost response');};
   window.ticket=setupOptionTicket({api,source:()=>({snapshotId:'synthetic-close'}),historical:()=>false,actor:()=>'synthetic-trader',
    instant:at=>displayInstant(at,optionZone),zone:()=>optionZone,onBooked:async()=>{}});
   await ticket.begin();
   for(const [id,value] of [['exchange','synthetic_exchange'],['commodity','gas'],['underlying','synthetic_future'],['right','call'],['strike','3']]){
    const control=document.getElementById('option-'+id);control.value=value;control.dispatchEvent(new Event('change',{bubbles:true}));
   }
   for(const id of ['book','legal-entity','counterparty','clearing-broker'])document.getElementById('option-'+id).selectedIndex=1;
   for(const [id,value] of [['side','buy'],['lots','2'],['premium','0.2'],['premium-date','2026-11-02'],['premium-style','premium_paid_up_front'],['memo','Synthetic clock check']])
    document.getElementById('option-'+id).value=value;
   window.optionExpiry=()=>[...document.querySelectorAll('#option-page .option-fact')].find(row=>row.querySelector('.option-fact-label').textContent==='Expiry').querySelector('.option-fact-value').textContent;
   window.optionBefore=optionExpiry();optionZone='America/Chicago';ticket.sync();
  })()`);
        const facts = await evaluate(
          "Object.fromEntries([...document.querySelectorAll('#option-page .option-fact')].map(row=>[row.querySelector('.option-fact-label').textContent,row.querySelector('.option-fact-value').textContent]))",
        );
        assert.equal(facts["Exchange contract"], "Synthetic Option");
        assert.equal(facts.Series, "Call 3");
        assert.doesNotMatch(
          await evaluate("document.querySelector('#option-page').textContent"),
          /synthetic_call|synthetic_option|From the backend/,
        );
        assert.equal(await evaluate("optionBefore"), "Dec 1, 2026, 8:30 PM");
        assert.equal(await evaluate("optionExpiry()"), "Dec 1, 2026, 2:30 PM");
        assert.equal(
          await evaluate(
            "document.querySelector('label[for=option-executed]').textContent",
          ),
          "Execution time · America/Chicago",
        );
        assert.equal(
          await evaluate("document.querySelector('#option-lots').value"),
          "2",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#option-premium-date').value",
          ),
          "2026-11-02",
        );
        assert.equal(
          await evaluate("document.querySelector('#option-memo').value"),
          "Synthetic clock check",
        );
        await evaluate(
          "document.querySelector('#option-page form').requestSubmit();new Promise(resolve=>setTimeout(resolve,20))",
        );
        assert.equal(await evaluate("optionSent.length"), 1);
        assert.equal(
          await evaluate(
            "document.querySelector('#option-page fieldset').disabled",
          ),
          true,
        );
        const retained = await evaluate(
          "Object.fromEntries(Object.entries(sessionStorage))",
        );
        assert.equal(Object.keys(retained).length, 1);
        const command = JSON.parse(Object.values(retained)[0]);
        assert.equal(command.path, "options/book");
        assert.equal(command.body.snapshotId, "synthetic-close");
        assert.equal(command.body.series, "synthetic_call");
        assert.equal(command.body.definitionRevisionId, "definition-a");
        assert.equal(command.body.lots, "2");
        assert.equal(command.body.premiumPaymentDate, "2026-11-02");
        assert.deepEqual(
          [
            command.body.clearingBrokerId,
            command.body.clearingBrokerRevision,
            command.body.executingBrokerId,
            command.body.positionEffect,
          ],
          ["synthetic-party", 1, null, null],
        );
        await evaluate("optionZone='UTC';ticket.sync()");
        assert.equal(await evaluate("optionExpiry()"), "Dec 1, 2026, 8:30 PM");
        assert.equal(
          await evaluate(
            "document.querySelector('label[for=option-executed]').textContent",
          ),
          "Execution time · UTC",
        );
        assert.equal(await evaluate("optionSent.length"), 1);
        assert.deepEqual(
          await evaluate("Object.fromEntries(Object.entries(sessionStorage))"),
          retained,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('#option-page fieldset').disabled",
          ),
          true,
        );
        assert.equal(
          await evaluate("document.querySelector('#option-retry').hidden"),
          false,
        );
      },
    );
  },
);

test(
  "an earlier option event status failure retains its request and cannot start a duplicate check",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await evaluate(`(async()=>{
  const {readOptionView}=await import('/futures-option-view.js');window.sent=[];window.asked=0;
  window.retained={operationId:'earlier-operation',path:'options/exercise',body:{tradeId:'t1',lots:'1'},uncertain:true};
  sessionStorage.setItem('option-lifecycle-request:trader:t1',JSON.stringify(retained));
  const api=async(path,body)=>{sent.push(path);if(path==='options/holding')return {tradeId:'t1',lots:'2',openLots:'2',events:[],commissions:[]};asked++;return new Promise((_,reject)=>{window.refuse=()=>reject(Error('Your permissions could not be read.'));});};
  const h={tradeId:'t1',component:'option',tradeReference:'T-1',instrumentReference:'I-1',book:'Synthetic book',revision:'1',executedAt:'2026-10-16T18:00:00Z',booking:{tradeDate:'2026-10-16'},currency:'USD'};
  const read=await readOptionView(api,{snapshotId:'s1'},h,{writes(){throw Error('No legacy write authority is needed for a status read.');},actor:()=>'trader',recorded(){}});
  read.view('America/Chicago').termsContent(document.querySelector('#host'));
  document.querySelector('#option-lifecycle-status').click();document.querySelector('#option-lifecycle-status').click();
  await new Promise(r=>setTimeout(r,20));window.during={asked,disabled:document.querySelector('#option-lifecycle-status').disabled};
  refuse();await new Promise(r=>setTimeout(r,20));
 })()`);
      assert.deepEqual(await evaluate("during"), { asked: 1, disabled: true });
      assert.deepEqual(await evaluate("sent"), [
        "options/holding",
        "options/status",
      ]);
      assert.match(
        await evaluate(
          "document.querySelector('.option-lifecycle [role=status]').textContent",
        ),
        /^Status not confirmed: Your permissions could not be read\./,
      );
      assert.equal(
        await evaluate(
          "document.querySelector('#option-lifecycle-status').disabled",
        ),
        false,
      );
      assert.deepEqual(
        await evaluate(
          "JSON.parse(sessionStorage.getItem('option-lifecycle-request:trader:t1'))",
        ),
        await evaluate("retained"),
      );
    }),
);
