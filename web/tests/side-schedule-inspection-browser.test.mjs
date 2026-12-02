import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  withBrowserPage,
  browserTestTimeout,
} from "./browser-page.mjs";

// Two Sides of `total` rows each: Side 0 has PV 320 a row and an operating day, Side 1 PV -302. A page asked for its totals carries them.
async function fixture(work, { single = false, windows = [] } = {}) {
  await withBrowserPage(
    '<link rel="stylesheet" href="/app.css"><div id="host"></div>',
    async (evaluate) => {
      await evaluate(`(async()=>{
   const {mountSideScheduleInspection}=await import('/side-schedule-inspection.js');
   const {keys}=(await import('/side-schedule-rows.js')).sideScheduleTable([],{instant:x=>x,sides:true});
   window.reads=[];window.held=[];window.hold=false;window.holdCalculation=false;window.deny=false;window.denied=0;window.patchRow={};window.windows=${JSON.stringify(windows)};window.total=59;
   const identity={tradeId:'trade',bindingId:'binding',revision:2,contextId:'retained',snapshotId:'snapshot'};
   const row={key:'10:0',operation:'output_guard',kind:'Payment',deliveryFrom:'2041-01-01',deliveryTo:'2041-01-02',start:'2041-01-01T09:00:00Z',end:'2041-01-02T09:00:00Z',observationFrom:null,observationTo:null,valueAt:'2041-02-10T00:00:00Z',paymentAt:'2041-02-10T00:00:00Z',quantity:'-100',price:'3.02',amount:'-302',discountFactor:'1',presentValue:'-302',quantityState:'Contractual',priceStates:['Projected'],quantitySpecification:{code:'synthetic_mmbtu'},currency:{code:'synthetic_usd'},quoteMultiplier:'1',operatingDate:null,paid:null,outstanding:null,lifecycle:{delivery:'Scheduled',due:'NotDue',cash:'NotTracked',economicClass:null,coverage:'Discounted',unavailableReason:null,fulfillment:null}};
   const usd={code:'synthetic_usd'},mmbtu={code:'synthetic_mmbtu'};
   window.api=async(path,body)=>{
    reads.push({path,body});if(deny)throw Object.assign(new Error('Access revoked'),{code:deny===true?'access_denied':deny});
    if(path==='trading/side-schedules/pivot'){
     const slots=body.sideSlot===null?[0,1]:[body.sideSlot];return {...identity,sideSlot:body.sideSlot,pivot:{spec:body.pivot,rows:total*slots.length,groups:slots.map(slot=>({
      dimensions:Object.fromEntries(body.pivot.groupBy.map(d=>[d,{key:d==='side'?String(slot):'2041-01',label:d==='side'?'Side '+(slot+1):'Jan 2041'}])),
      kind:'Payment',quantitySpecification:mmbtu,quantityReferenceKind:'quantity_specification',currency:usd,quantityLabel:'MMBtu',currencyLabel:'USD',rows:total,
      values:Object.fromEntries(body.pivot.measures.map(m=>[m,{value:m==='quantity'?'123456':m==='rowCount'?String(total):'654321',reason:null}]))
     }))}};
    }
    if(body.sideSlot===null)return {...identity,sides:[{slot:0,sideId:'delivery',family:'gas',manifest:'m0',windows:window.windows},{slot:1,sideId:'payment',family:'floating',manifest:'m1',windows:window.windows}]};
    const selected={...identity,window:body.window,sideSlot:body.sideSlot,sideId:body.sideSlot===0?'delivery':'payment',manifest:body.sideSlot===0?'m0':'m1'};
    if(body.contribution&&holdCalculation)await new Promise(resolve=>held.push(resolve));
    if(body.contribution)return {...selected,page:{side:'payment',manifest:selected.manifest,contribution:body.contribution,valueBasis:'unit_side_v1',tradeQuantityScale:'100',membershipNumerator:'-1',membershipDenominator:'1',offset:body.offset,total:59,rows:[{key:'2:0',role:'source',operation:'price_lookup',kind:'price',value:'3',presence:'Resolved',deliveryFrom:row.deliveryFrom,deliveryTo:row.deliveryTo,start:row.start,end:row.end,observationFrom:row.deliveryFrom,observationTo:row.deliveryTo,valueAt:row.valueAt,paymentDate:body.sideSlot===1?'2041-02-10':null,unit:null,currency:null,quantityState:null,priceStates:['Projected'],inputs:[],bindings:[],fixingAt:'2041-01-01T12:00:00Z',contractFrom:row.deliveryFrom,contractTo:row.deliveryTo,lineage:[]}]}};
    const pv=body.sideSlot===0?320:-302;
    const rows=Array.from({length:Math.max(0,Math.min(body.limit,total-body.offset))},(_,n)=>({...row,key:'10:'+(body.offset+n),operatingDate:body.sideSlot===0?'2041-01-01':null,presentValue:String(pv),...patchRow}));
    const totals=body.totals?{totals:{rows:total,presentValue:String(pv*total),currency:usd,currencyLabel:'USD',presentValueReason:null,kinds:[{kind:'Payment',rows:total,quantity:String(-100*total),quantitySpecification:mmbtu,quantityLabel:'MMBtu',quantityReason:null,amount:String(-302*total),currency:usd,currencyLabel:'USD',amountReason:null}]}}:{};
    const result={...selected,page:{side:body.sideSlot===0?'delivery':'payment',manifest:selected.manifest,valuationAt:'2040-12-18T16:00:00Z',knownAt:'2040-12-18T17:00:00Z',offset:body.offset,total,rows,...totals}};
    if(hold&&body.sideSlot===0)return new Promise(resolve=>held.push(()=>resolve(result)));
    return result;
   };
   window.until=async(f,tries=300)=>{for(let n=0;n<tries&&!f();n++)await new Promise(r=>setTimeout(r,10));if(!f())throw Error('Inspector did not settle');};
   window.find=selector=>document.querySelector(selector);
   window.statusText=()=>find('[role=status]').textContent;
   window.shownRows=()=>[...document.querySelectorAll('.inspection-rows .tabulator-tableholder .tabulator-row')].filter(r=>r.offsetParent!==null);
   window.rowKeys=()=>shownRows().map(r=>r.dataset.rowKey);
   window.cellText=(key,column)=>{const row=shownRows().find(r=>r.dataset.rowKey===key);return row?.querySelector('.tabulator-cell[tabulator-field="c'+keys.indexOf(column)+'"]')?.textContent;};
   window.field=column=>'c'+keys.indexOf(column);
   window.counted=()=>[...document.querySelectorAll('.inspection-rows .table-row-count')].find(c=>c.offsetParent!==null).textContent;
   window.tabs=()=>[...document.querySelectorAll('.side-schedule-inspection .dock-tab')];
   window.tab=label=>tabs().find(t=>t.textContent===label);
   // Moves a Side tab from its menu, as the keyboard or a right-click does; a drag makes the same move.
   window.moveTab=async(label,item)=>{tab(label).dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,clientX:10,clientY:10}));
    await until(()=>[...document.querySelectorAll('.dock-menu [role=menuitem]')].some(i=>i.textContent===item));
    [...document.querySelectorAll('.dock-menu [role=menuitem]')].find(i=>i.textContent===item).click();};
   window.groupRows=()=>[...document.querySelectorAll('.side-schedule-inspection .dock-group')].map(g=>[...g.querySelectorAll('.tabulator-tableholder .tabulator-row')].filter(r=>r.offsetParent!==null).map(r=>r.dataset.rowKey.split('|')[0]).filter((v,i,a)=>a.indexOf(v)===i));
   // A settled status precedes the grid drawing its rows; a row's calculation button is waited for before it is pressed.
   window.calculation=async(n=0)=>{await until(()=>document.querySelectorAll('.inspection-calculation').length>n);return document.querySelectorAll('.inspection-calculation')[n];};
   window.done=()=>/^[\\d,]+ (of [\\d,]+ )?(rows|delivery windows)/.test(statusText())&&!statusText().startsWith('Reading');
   window.mount=()=>{window.dispose=mountSideScheduleInspection(find('#host'),{api,...${single ? "{side:{slot:0}}" : "{}"},onDenied:()=>{denied++;},position:{context:{snapshotId:'snapshot',knowledgeMode:'current',convention:'trading_workspace_v1'},tradeId:'trade',bindingId:'binding',revision:2,instrumentType:'physical_gas'},instant:x=>window.displayInstant?.(x)??x});};
  })()`);
      await work(evaluate);
    },
  );
}

test(
  "every Side shows its rows at once in one table, read without being asked and pinned to the certified context",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate("(async()=>{total=3;mount();await until(done);})()");
      assert.equal(
        await evaluate(
          "document.querySelectorAll('.schedule-pivot-menu[open]').length",
        ),
        0,
        "native rows appear before opening any pivot control",
      );
      assert.equal(
        await evaluate("tab('All Sides').getAttribute('aria-selected')"),
        "true",
        "every Side shows first, in the All Sides tab",
      );
      assert.deepEqual(await evaluate("rowKeys()"), [
        "0|10:0",
        "0|10:1",
        "0|10:2",
        "1|10:0",
        "1|10:1",
        "1|10:2",
      ]);
      assert.deepEqual(
        await evaluate("[cellText('0|10:0','side'),cellText('1|10:0','side')]"),
        ["Gas · Side 1", "Floating · Side 2"],
      );
      assert.deepEqual(
        await evaluate("[cellText('0|10:0','pv'),cellText('1|10:0','pv')]"),
        ["320", "-302"],
      );
      assert.deepEqual(
        await evaluate(
          "reads.map(r=>[r.body.sideSlot,r.body.offset,r.body.limit,r.body.totals??false])",
        ),
        [
          [null, 0, 128, false],
          [0, 0, 128, true],
          [1, 0, 128, true],
        ],
      );
      assert.equal(
        await evaluate("reads[1].body.position.context.knowledgeMode"),
        "retained",
      );
      assert.equal(
        await evaluate("reads[1].body.position.context.contextId"),
        "retained",
      );
      assert.match(
        await evaluate("statusText()"),
        /^6 rows · Valued 2040-12-18T16:00:00Z · Known 2040-12-18T17:00:00Z/,
      );
      assert.deepEqual(
        await evaluate(
          "[...document.querySelectorAll('.tabulator-calcs-holder .tabulator-cell[tabulator-field=\"'+field('pv')+'\"] .grid-total-line')].map(l=>l.textContent)",
        ),
        ["960", "-906"],
        "each Side is totalled below the rows by the backend",
      );
    });
  },
);

test(
  "every Side is a tab beside All Sides, and a Side tab shows the rows of that Side alone with no further read",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate("(async()=>{total=3;mount();await until(done);})()");
      assert.deepEqual(
        await evaluate(
          "tabs().map(t=>[t.textContent,t.getAttribute('aria-selected')])",
        ),
        [
          ["All Sides", "true"],
          ["Gas · Side 1", "false"],
          ["Floating · Side 2", "false"],
        ],
      );
      const read = await evaluate("reads.length");
      await evaluate(
        "(async()=>{tab('Floating · Side 2').click();await until(()=>rowKeys().length===3&&rowKeys().every(k=>k.startsWith('1|')));})()",
      );
      assert.equal(await evaluate("reads.length"), read);
      assert.equal(
        await evaluate(
          "[...document.querySelectorAll('.tabulator-col[tabulator-field=\"'+field('side')+'\"]')].some(c=>c.offsetParent!==null&&c.closest('[role=tabpanel]')?.id===tab('Floating · Side 2').getAttribute('aria-controls'))",
        ),
        false,
        "a Side tab names no Side column",
      );
      await evaluate(
        "(async()=>{tab('All Sides').click();await until(()=>rowKeys().length===6);})()",
      );
    });
  },
);

test(
  "Side tabs are arranged side by side or one above another, and the arrangement is kept for the next trade of its kind",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=3;mount();await until(done);tab('Gas · Side 1').click();await moveTab('Floating · Side 2','Move to new group right');await until(()=>groupRows().length===2&&groupRows().every(g=>g.length));})()",
      );
      assert.ok(
        await evaluate(
          "!!document.querySelector('.side-schedule-inspection .dock-split[data-direction=row]')",
        ),
        "the Sides stand side by side",
      );
      assert.deepEqual(await evaluate("groupRows()"), [["0"], ["1"]]);
      await evaluate(
        "(async()=>{dispose();mount();await until(()=>done()&&groupRows().length===2&&groupRows().every(g=>g.length));})()",
      );
      assert.deepEqual(
        await evaluate("groupRows()"),
        [["0"], ["1"]],
        "the next trade of the kind opens as it was arranged",
      );
      await evaluate(
        "(async()=>{await moveTab('Floating · Side 2','Move to group…');await until(()=>document.querySelectorAll('.dock-menu [role=menuitem]').length&&[...document.querySelectorAll('.dock-menu [role=menuitem]')].some(i=>i.textContent.startsWith('Group 1')));[...document.querySelectorAll('.dock-menu [role=menuitem]')].find(i=>i.textContent.startsWith('Group 1')).click();await until(()=>groupRows().length===1);await moveTab('Floating · Side 2','Move to new group below');await until(()=>groupRows().length===2);})()",
      );
      assert.ok(
        await evaluate(
          "!!document.querySelector('.side-schedule-inspection .dock-split[data-direction=column]')",
        ),
        "or one above the other",
      );
    });
  },
);

test(
  "Side panes stay in sight inside a page pane that is maximized",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      // The Blotter maximizes its Details pane by marking its own dock; the Side tabs are a dock inside that pane.
      await evaluate(
        "{const outer=document.createElement('div');outer.className='tab-dock';outer.dataset.maximized='';find('#host').replaceWith(outer);const host=document.createElement('div');host.id='host';outer.append(host);}",
      );
      await evaluate(
        "(async()=>{total=3;mount();await until(done);await moveTab('Floating · Side 2','Move to new group right');await until(()=>groupRows().length===2);})()",
      );
      assert.deepEqual(
        await evaluate(
          "[...document.querySelectorAll('.side-schedule-inspection :is(.dock-group,.dock-split)')].map(g=>getComputedStyle(g).display)",
        ),
        ["flex", "flex", "flex"],
      );
    });
  },
);

test(
  "the rows group under their Sides when asked, month rows included",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(
      async (evaluate) => {
        await evaluate("(async()=>{total=3;mount();await until(done);})()");
        assert.equal(
          await evaluate(
            "document.querySelectorAll('.inspection-rows .tabulator-group').length",
          ),
          0,
        );
        await evaluate(
          "(async()=>{find('.inspection-group').click();await until(()=>document.querySelectorAll('.inspection-rows .tabulator-group').length===2);})()",
        );
        assert.equal(
          await evaluate(
            "find('.inspection-group').getAttribute('aria-pressed')",
          ),
          "true",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelectorAll('.inspection-rows .tabulator-group')].map(g=>g.textContent)",
          ),
          ["Gas · Side 1 · 1 row", "Floating · Side 2 · 1 row"],
        );
        await evaluate(
          "(async()=>{find('.inspection-group').click();await until(()=>!document.querySelector('.inspection-rows .tabulator-group'));})()",
        );
      },
      { windows: [{ id: "2041-01-01", label: "Jan 2041" }] },
    );
  },
);

test(
  "the grid shown is kept as rows arrive and as it is grouped, with the filters the person set",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(`(async()=>{total=300;hold=true;mount();await until(()=>held.length===1);held.shift()();await until(()=>rowKeys().length>0&&held.length===1);
   window.firstTable=find('.inspection-rows .tabulator');const search=find('.inspection-rows .table-search');search.value='Floating';search.dispatchEvent(new Event('input',{bubbles:true}));
   hold=false;held.shift()();await until(done);})()`);
      assert.equal(
        await evaluate("find('.inspection-rows .tabulator')===firstTable"),
        true,
        "rows arriving update the grid shown",
      );
      assert.deepEqual(
        await evaluate(
          "[find('.inspection-rows .table-search').value,counted()]",
        ),
        ["Floating", "300 of 600 rows"],
      );
      await evaluate(
        "(async()=>{find('.inspection-group').click();await until(()=>document.querySelector('.inspection-rows .tabulator-group'));})()",
      );
      assert.deepEqual(
        await evaluate(
          "[find('.inspection-rows .table-search').value,counted(),[...document.querySelectorAll('.inspection-rows .tabulator-group')].length]",
        ),
        ["Floating", "300 of 600 rows", 1],
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('.inspection-rows .tabulator-tableholder .tabulator-calcs').length",
        ),
        0,
        "the Side totals stay pinned once below the rows, not repeated in each group",
      );
    });
  },
);

test(
  "a selected ticket Side has no Side tabs",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(
      async (evaluate) => {
        await evaluate("(async()=>{total=3;mount();await until(done);})()");
        assert.equal(await evaluate("tabs().length"), 0);
      },
      { single: true },
    );
  },
);

test(
  "a selected ticket Side offers no grouping by Side",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(
      async (evaluate) => {
        await evaluate("(async()=>{total=3;mount();await until(done);})()");
        assert.equal(await evaluate("find('.inspection-group')"), null);
      },
      { single: true },
    );
  },
);

test(
  "a long Side is read in bounded pages to its last row and shown a page at a time",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate("(async()=>{total=300;mount();await until(done);})()");
      assert.deepEqual(
        await evaluate(
          "reads.slice(1).map(r=>[r.body.sideSlot,r.body.offset,r.body.limit])",
        ),
        [
          [0, 0, 128],
          [0, 128, 128],
          [0, 256, 128],
          [1, 0, 128],
          [1, 128, 128],
          [1, 256, 128],
        ],
      );
      assert.deepEqual(
        await evaluate("reads.slice(1).map(r=>!!r.body.totals)"),
        [true, false, false, true, false, false],
        "totals are asked for once a Side",
      );
      assert.ok(
        await evaluate("rowKeys().length<=100&&rowKeys()[0]==='0|10:0'"),
        "the grid shows the first page of the rows",
      );
      await evaluate(
        "(async()=>{find('.inspection-rows .tabulator-paginator [data-page=\"last\"]').click();await until(()=>rowKeys()[0]==='1|10:200');})()",
      );
      assert.ok(
        await evaluate("rowKeys().every(k=>k.startsWith('1|10:2'))"),
        "its last page holds the last rows",
      );
      assert.equal(await evaluate("counted()"), "600 of 600 rows");
      assert.match(await evaluate("statusText()"), /^600 rows · /);
      await evaluate(
        "(async()=>{const search=find('.inspection-rows .table-search');search.value='Floating';search.dispatchEvent(new Event('input',{bubbles:true}));await until(()=>rowKeys()[0]?.startsWith('1|'));})()",
      );
      assert.ok(
        await evaluate("rowKeys().every(k=>k.startsWith('1|'))"),
        "the rows filter across every Side",
      );
    });
  },
);

test(
  "a delivery window is a month row of its totals, and opening it reads its rows",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(
      async (evaluate) => {
        await evaluate("(async()=>{total=130;mount();await until(done);})()");
        assert.deepEqual(
          await evaluate(
            "reads.slice(1).map(r=>[r.body.sideSlot,r.body.window,r.body.offset,r.body.limit,!!r.body.totals])",
          ),
          [
            [0, "2041-01-01", 0, 1, true],
            [0, "2041-02-01", 0, 1, true],
            [1, "2041-01-01", 0, 1, true],
            [1, "2041-02-01", 0, 1, true],
          ],
          "each month is totalled with one row read",
        );
        assert.deepEqual(await evaluate("rowKeys()"), [
          "0|2041-01-01",
          "0|2041-02-01",
          "1|2041-01-01",
          "1|2041-02-01",
        ]);
        assert.deepEqual(
          await evaluate(
            "['from','kind','quantity','pv'].map(c=>cellText('1|2041-02-01',c))",
          ),
          ["Feb 2041", "Payment · 130 rows", "-13,000", "-39,260"],
        );
        assert.match(
          await evaluate("statusText()"),
          /^4 delivery windows · open one to read its rows · Valued/,
        );
        await evaluate(
          "(async()=>{find('.tabulator-row[data-row-key=\"1|2041-02-01\"] .tabulator-data-tree-control').click();await until(()=>reads.length===7&&!statusText().startsWith('Reading'));})()",
        );
        assert.deepEqual(
          await evaluate(
            "reads.slice(5).map(r=>[r.body.sideSlot,r.body.window,r.body.offset,r.body.limit,!!r.body.totals])",
          ),
          [
            [1, "2041-02-01", 1, 128, false],
            [1, "2041-02-01", 129, 128, false],
          ],
        );
        await evaluate("until(()=>rowKeys().includes('1|2041-02-01|10:0'))");
        assert.match(await evaluate("statusText()"), /^4 delivery windows · /);
        await evaluate(
          "(async()=>{document.querySelectorAll('.inspection-calculation')[0].click();await until(()=>find('.inspection-steps'));})()",
        );
        assert.deepEqual(
          await evaluate(
            "[reads.at(-1).body.sideSlot,reads.at(-1).body.window]",
          ),
          [1, "2041-02-01"],
          "a row is calculated in its own delivery window",
        );
      },
      {
        windows: [
          { id: "2041-01-01", label: "Jan 2041" },
          { id: "2041-02-01", label: "Feb 2041" },
        ],
      },
    );
  },
);

test(
  "a month opened while other months are still being totalled reads its rows first, and every month is still totalled",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(
      async (evaluate) => {
        // January's totals arrive; February's read is held while January is opened.
        await evaluate(`(async()=>{total=3;hold=true;mount();await until(()=>held.length===1);held.shift()();
   await until(()=>held.length===1&&cellText('0|2041-01-01','kind')==='Payment · 3 rows');
   find('.tabulator-row[data-row-key="0|2041-01-01"] .tabulator-data-tree-control').click();hold=false;held.shift()();await until(done);})()`);
        assert.deepEqual(
          await evaluate(
            "reads.slice(1).map(r=>[r.body.sideSlot,r.body.window,r.body.offset])",
          ),
          [
            [0, "2041-01-01", 0],
            [0, "2041-02-01", 0],
            [0, "2041-01-01", 1],
            [1, "2041-01-01", 0],
            [1, "2041-02-01", 0],
          ],
        );
        assert.deepEqual(
          await evaluate(
            "['0|2041-02-01','1|2041-01-01','1|2041-02-01'].map(k=>cellText(k,'kind'))",
          ),
          ["Payment · 3 rows", "Payment · 3 rows", "Payment · 3 rows"],
        );
        assert.deepEqual(
          await evaluate("rowKeys().filter(k=>k.startsWith('0|2041-01-01|'))"),
          ["0|2041-01-01|10:0", "0|2041-01-01|10:1", "0|2041-01-01|10:2"],
        );
      },
      {
        windows: [
          { id: "2041-01-01", label: "Jan 2041" },
          { id: "2041-02-01", label: "Feb 2041" },
        ],
      },
    );
  },
);

test(
  "a new product receives the common inspector and totals its opaque native windows",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(`(async()=>{
   const {withSideSchedules,genericPositionView}=await import('/position-schedules.js');
   const api=async(path,body)=>{reads.push({path,body});const identity={tradeId:'new-trade',bindingId:'new-binding',revision:1,contextId:'retained',snapshotId:'snapshot'};
    if(body.sideSlot===null)return {...identity,sides:[{slot:9,sideId:'new-side',family:'synthetic',manifest:'new-manifest',windows:[{id:'native-a',label:'First period'},{id:'native-b',label:'Second period'}]}]};
    return {...identity,window:body.window,sideSlot:9,sideId:'new-side',manifest:'new-manifest',page:{manifest:'new-manifest',valuationAt:'2040-12-18T00:00:00Z',knownAt:'2040-12-19T00:00:00Z',offset:0,total:0,rows:[],
     totals:{rows:0,presentValue:null,currency:null,presentValueReason:'no_rows',kinds:[]}}};
   };
   const holding={tradeId:'new-trade',bindingId:'new-binding',revision:'1',tradeReference:'Synthetic trade',instrumentReference:'Synthetic instrument',instrumentType:'new_product'};
   const view=withSideSchedules(genericPositionView(holding),api,{snapshotId:'snapshot',convention:'independent_side_financial_swap_v2'},holding,()=>{}).view('UTC');
   window.dispose=view.schedules(find('#host'));
   await until(()=>rowKeys().length===2&&!statusText().startsWith('Reading'));
  })()`);
      assert.deepEqual(
        await evaluate(
          "[cellText('9|native-a','from'),cellText('9|native-a','kind'),cellText('9|native-a','pv'),cellText('9|native-a','side')]",
        ),
        [
          "First period",
          "0 rows",
          "Not totalled: no rows",
          "Synthetic · Side 10",
        ],
      );
      assert.deepEqual(
        await evaluate(
          "reads.slice(1).map(r=>[r.body.sideSlot,r.body.window])",
        ),
        [
          [9, "native-a"],
          [9, "native-b"],
        ],
      );
      assert.equal(
        await evaluate("reads.at(-1).body.position.context.convention"),
        "trading_workspace_v1",
      );
    });
  },
);

test(
  "a view taken down reads nothing more, and a late answer draws nothing",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{hold=true;mount();await until(()=>held.length===1);})()",
      );
      const before = await evaluate("reads.length");
      await evaluate(
        "(async()=>{dispose();held.shift()();await new Promise(r=>setTimeout(r,150));})()",
      );
      assert.equal(await evaluate("reads.length"), before);
      assert.equal(await evaluate("find('#host').children.length"), 0);
    });
  },
);

for (const refusal of [
  "access_denied",
  "position_unavailable",
  "position_facts",
  "side_schedule_missing",
])
  test(
    refusal +
      " clears previously authorized rows and active controls and notifies the parent",
    { skip: !browserAvailable, timeout: browserTestTimeout },
    async () => {
      await fixture(async (evaluate) => {
        await evaluate(
          `(async()=>{total=3;mount();await until(done);deny='${refusal}';(await calculation()).click();await until(()=>statusText().includes('Access revoked'));})()`,
        );
        assert.equal(await evaluate("denied"), 1);
        assert.equal(
          await evaluate(
            "find('.inspection-panes').children.length+document.querySelectorAll('.inspection-rows,.dock-tab').length",
          ),
          0,
        );
        assert.equal(
          await evaluate("find('.inspection-evidence').children.length"),
          0,
        );
        assert.equal(await evaluate("find('.inspection-more').hidden"), true);
      });
    },
  );

test(
  "unavailable plan rows keep their dates and reason without a calculation or fabricated zero",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=2;patchRow={quantity:null,price:null,amount:null,discountFactor:null,presentValue:null,lifecycle:{delivery:'InProgress',due:null,cash:null,economicClass:null,coverage:null,unavailableReason:'gas_delivery_lifecycle',fulfillment:'NotTracked'}};mount();await until(done);})()",
      );
      assert.equal(
        await evaluate("find('.inspection-calculation').disabled"),
        true,
      );
      assert.match(
        await evaluate("statusText()"),
        /Valuation unavailable: Gas delivery lifecycle$/,
      );
      assert.deepEqual(
        await evaluate(
          "[cellText('0|10:0','from'),cellText('0|10:0','pv'),cellText('0|10:0','unavailable')]",
        ),
        ["2041-01-01T09:00:00Z", "", "Gas delivery lifecycle"],
      );
    });
  },
);

test(
  "an explicitly timed cash Side displays its payment instant in the user zone and keeps the raw instant in its title",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{const {displayExactInstant}=await import('/market-view.js');displayInstant=at=>displayExactInstant(at,'America/Chicago');total=1;patchRow={deliveryFrom:null,deliveryTo:null,start:null,end:null,valueAt:'2041-02-10T08:30:00.123456Z',paymentAt:'2041-02-10T08:30:00.123456Z',paymentTiming:'instant'};mount();await until(done);})()",
      );
      const payment = await evaluate("cellText('0|10:0','payment')");
      assert.match(payment, /02:30/);
      assert.match(payment, /CST|America\/Chicago/);
      assert.equal(
        await evaluate(
          "find('.tabulator-row[data-row-key=\"0|10:0\"] .tabulator-cell[tabulator-field=\"'+field('payment')+'\"] [title]')?.title",
        ),
        "2041-02-10T08:30:00.123456Z",
      );
    });
  },
);

test(
  "unknown payment timing cannot silently become a contractual date",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=1;patchRow={paymentTiming:'inferred_time'};mount();await until(()=>statusText().includes('payment timing'));})()",
      );
      assert.deepEqual(await evaluate("rowKeys()"), []);
    });
  },
);

test(
  "ordinary calculation read failure retains the authorized schedule and permits retry",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=3;mount();await until(done);deny='temporary_service_failure';(await calculation()).click();await until(()=>find('.inspection-evidence').textContent.includes('Access revoked'));})()",
      );
      assert.equal(await evaluate("denied"), 0);
      assert.equal(await evaluate("cellText('0|10:0','pv')"), "320");
      await evaluate(
        "(async()=>{deny=false;find('.inspection-calculation').click();await until(()=>find('.inspection-steps'));})()",
      );
      assert.match(
        await evaluate("find('.inspection-evidence').textContent"),
        /^Unit Side calculation · Gas · Side 1 · booked quantity scale/,
      );
    });
  },
);

test(
  "a Side whose read fails says why while the other Sides are read, and is read again only when asked",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=200;window.api=(next=>async(path,body)=>{if(body.offset===128&&body.sideSlot===0&&!window.recovered)throw Object.assign(new Error('Service unavailable'),{code:'temporary_service_failure'});return next(path,body);})(api);mount();await until(()=>statusText().includes('Service unavailable')&&!find('.side-schedule-inspection [role=status]').hasAttribute('aria-busy'));})()",
      );
      assert.deepEqual(
        await evaluate(
          "reads.slice(1).map(r=>[r.body.sideSlot,r.body.offset])",
        ),
        [
          [0, 0],
          [1, 0],
          [1, 128],
        ],
        "the other Side is still read after the failed one",
      );
      assert.equal(
        await evaluate("[denied,counted()].join()"),
        "0,328 of 328 rows",
      );
      assert.match(
        await evaluate("statusText()"),
        /^Gas · Side 1 could not be read: Service unavailable/,
      );
      assert.equal(await evaluate("find('.inspection-more').hidden"), false);
      const failed = await evaluate("reads.length");
      await evaluate("new Promise(r=>setTimeout(r,150))");
      assert.equal(
        await evaluate("reads.length"),
        failed,
        "a failed read is not repeated unasked",
      );
      await evaluate(
        "(async()=>{recovered=true;find('.inspection-more').click();await until(done);})()",
      );
      assert.match(await evaluate("statusText()"), /^400 rows · /);
      assert.deepEqual(
        await evaluate(
          `reads.slice(${failed}).map(r=>[r.body.sideSlot,r.body.offset])`,
        ),
        [[0, 128]],
      );
      assert.equal(await evaluate("find('.inspection-more').hidden"), true);
    });
  },
);

test(
  "a long Side is read without being asked up to its first 4,096 rows, and the rest when asked",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=4200;mount();await until(()=>reads.length===1+2*32&&!statusText().startsWith('Reading'),3000);})()",
      );
      assert.match(
        await evaluate("statusText()"),
        /^8,192 of 8,400 rows read · /,
      );
      assert.equal(await evaluate("find('.inspection-all').hidden"), false);
      await evaluate("new Promise(r=>setTimeout(r,150))");
      assert.equal(
        await evaluate("reads.length"),
        65,
        "no more is read unasked",
      );
      await evaluate(
        "(async()=>{find('.inspection-all').click();await until(done,3000);})()",
      );
      assert.deepEqual(
        await evaluate(
          "reads.slice(65).map(r=>[r.body.sideSlot,r.body.offset])",
        ),
        [
          [0, 4096],
          [1, 4096],
        ],
      );
      assert.match(await evaluate("statusText()"), /^8,400 rows · /);
      assert.equal(await evaluate("find('.inspection-all').hidden"), true);
    });
  },
);

test(
  "the status is announced once reading settles, not at every page",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=3;hold=true;mount();await until(()=>held.length===1);})()",
      );
      assert.equal(
        await evaluate(
          "find('.side-schedule-inspection [role=status]').getAttribute('aria-busy')",
        ),
        "true",
      );
      await evaluate(
        "(async()=>{hold=false;held.shift()();await until(done);})()",
      );
      assert.equal(
        await evaluate(
          "find('.side-schedule-inspection [role=status]').hasAttribute('aria-busy')",
        ),
        false,
      );
    });
  },
);

test(
  "a selected ticket Side reads only that Side and names no Side column",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(
      async (evaluate) => {
        await evaluate("(async()=>{total=3;mount();await until(done);})()");
        assert.equal(
          await evaluate("reads.filter(r=>r.body.sideSlot===null).length"),
          1,
        );
        assert.equal(
          await evaluate(
            "reads.filter(r=>r.body.sideSlot!==null).every(r=>r.body.sideSlot===0)",
          ),
          true,
        );
        assert.equal(
          await evaluate(
            "find('.inspection-rows .tabulator-col[tabulator-field=\"side\"]')?.offsetParent??null",
          ),
          null,
        );
        assert.deepEqual(await evaluate("rowKeys()"), [
          "0|10:0",
          "0|10:1",
          "0|10:2",
        ]);
      },
      { single: true },
    );
  },
);

test(
  "calculation paging retains its table and horizontal place until the replacement is ready",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        "(async()=>{total=3;mount();await until(done);(await calculation()).click();await until(()=>find('.inspection-steps'));const style=document.createElement('style');style.textContent='.inspection-steps{width:240px;overflow:auto}';document.head.append(style);const steps=find('.inspection-steps');steps.scrollLeft=120;window.oldSteps=steps;holdCalculation=true;find('.inspection-calculation').click();await until(()=>held.length===1);})()",
      );
      assert.equal(
        await evaluate(
          "oldSteps.isConnected&&find('.inspection-evidence').inert&&find('.inspection-evidence').getAttribute('aria-busy')==='true'",
        ),
        true,
      );
      await evaluate(
        "(async()=>{held.shift()();await until(()=>find('.inspection-steps')!==oldSteps);})()",
      );
      assert.equal(await evaluate("find('.inspection-steps').scrollLeft"), 120);
      assert.equal(await evaluate("find('.inspection-evidence').inert"), false);
    });
  },
);

for (const zone of ["America/Chicago", "Asia/Kathmandu"])
  test(
    "calculation payment dates stay contractual in " + zone,
    { skip: !browserAvailable, timeout: browserTestTimeout },
    async () => {
      await fixture(async (evaluate) => {
        await evaluate(`(async()=>{window.displayInstant=x=>new Intl.DateTimeFormat('en-US',{timeZone:'${zone}',dateStyle:'medium',timeStyle:'short'}).format(new Date(x));total=1;mount();await until(done);
   (await calculation(1)).click();await until(()=>find('.inspection-steps')&&reads.at(-1).body.sideSlot===1);})()`);
        assert.equal(
          await evaluate(
            "find('.inspection-steps tbody tr').children[8].textContent",
          ),
          "Feb 10, 2041",
        );
        assert.equal(
          await evaluate(
            "find('.inspection-steps tbody tr').children[11].textContent",
          ),
          await evaluate("displayInstant('2041-01-01T12:00:00Z')"),
        );
        await evaluate(
          "(async()=>{document.querySelectorAll('.inspection-calculation')[0].click();await until(()=>reads.at(-1).body.sideSlot===0&&!find('.inspection-evidence').inert);})()",
        );
        assert.equal(
          await evaluate(
            "find('.inspection-steps tbody tr').children[8].textContent",
          ),
          await evaluate("displayInstant('2041-02-10T00:00:00Z')"),
        );
      });
    },
  );

test(
  "Side pivots read complete scope separately from the loaded pages and preserve native rows when returning",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await fixture(async (evaluate) => {
      await evaluate(
        '(async()=>{total=3;mount();await until(done);document.querySelector(".schedule-pivot-menu").open=true;document.querySelector(".schedule-pivot-apply").click();await until(()=>document.querySelector(".schedule-pivot-status").textContent.includes("Complete schedule"));})()',
      );
      const pivot = await evaluate(
        "reads.find(r=>r.path==='trading/side-schedules/pivot').body",
      );
      assert.equal(pivot.sideSlot, null);
      assert.equal(pivot.position.context.contextId, "retained");
      assert.deepEqual(pivot.pivot.groupBy, ["side", "operatingMonth"]);
      await evaluate(
        'until(()=>document.querySelector(".schedule-pivot-table").textContent.includes("123,456"))',
      );
      assert.equal(
        await evaluate('document.querySelector(".inspection-rows").hidden'),
        true,
      );
      await evaluate('document.querySelector(".schedule-pivot-back").click()');
      assert.equal(
        await evaluate('document.querySelector(".inspection-rows").hidden'),
        false,
      );
      assert.equal(await evaluate("rowKeys().length"), 6);
      await evaluate(
        "(async()=>{tab('Floating · Side 2').click();await until(()=>rowKeys().length===3);const pane=document.getElementById(tab('Floating · Side 2').getAttribute('aria-controls'));pane.querySelector('.schedule-pivot-apply').click();await until(()=>reads.filter(r=>r.path==='trading/side-schedules/pivot').length===2);})()",
      );
      assert.equal(
        await evaluate(
          "reads.filter(r=>r.path==='trading/side-schedules/pivot')[1].body.sideSlot",
        ),
        1,
      );
    });
  },
);
