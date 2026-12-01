import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

// The split section draws what the backend's split read says (D503): its refusal, and why it suggests no successor share.
const browser={skip:!browserAvailable,timeout:browserTestTimeout};
const cut={periodFrom:'2041-01-01',periodThrough:'2041-01-15',keptDays:15,periodDays:31,periodStart:'2041-01-01',periodEnd:'2041-01-31',
 calendarDays:31,keptCut:true,stated:false,limitPeriod:'delivery_month',totalBasis:'per_period_v1',totalMinimum:'29000',totalMaximum:'32000',changeCount:10};
const kept={totalMinimum:'14032.258064516129032258',totalMaximum:'15483.870967741935483871'};
const read=(successor,successorWithheld)=>({cut,kept:['totalMinimum','totalMaximum','changeCount'],successor,
 suggestion:{kept,successor:null,belowStep:[],successorWithheld},withheld:null,refusal:null});
const draw=value=>`(async()=>{
 const {renderSwingSplit}=await import('/gas-swing-split.js'),host=document.querySelector('#host');
 renderSwingSplit(host,${JSON.stringify(value)},{kept:{},successor:{}},'MMBtu',{edit(){},suggest(){}},false);
 const text=role=>host.querySelector('[data-role='+role+']')?.textContent??null;
 return {hidden:host.hidden,refusal:text('swing-split-refusal'),alert:host.querySelector('[data-role=swing-split-refusal]')?.getAttribute('role')??null,
  period:text('swing-split-period'),successor:text('swing-split-successor-withheld'),suggest:text('swing-split-suggest')};
})()`;
const page='<div id="host" hidden></div>';

test('a refused extension of a cut term shows the backend message alone',browser,()=>withBrowserPage(page,async evaluate=>{
 const message='The new terms run a swing source past 2041-01-31. Synthetic refusal text.';
 assert.deepEqual(await evaluate(draw({cut:null,kept:[],successor:[],suggestion:null,withheld:null,
  refusal:{code:'gas_amendment_swing_extension',message}})),
  {hidden:false,refusal:message,alert:'alert',period:null,successor:null,suggest:null});
}));

test('the successor note says why no share of the cut period is suggested for the new terms',browser,()=>withBrowserPage(page,async evaluate=>{
 const days=await evaluate(draw(read(['totalMinimum','totalMaximum','changeCount'],'other_days')));
 assert.equal(days.successor,'No totals are suggested for the new terms: their first period is not the rest of this period.');
 assert.equal(days.suggest,'Suggest totals pro rata by days');
 assert.equal(days.refusal,null);
 const shape=await evaluate(draw(read(['totalMinimum','totalMaximum'],'other_shape')));
 assert.equal(shape.successor,'No totals are suggested for the new terms: their right limits periods another way.');
 assert.equal((await evaluate(draw(read(['totalMinimum','totalMaximum','changeCount'],null)))).successor,null);
}));
