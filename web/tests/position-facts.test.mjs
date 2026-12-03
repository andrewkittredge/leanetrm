import test from 'node:test';
import assert from 'node:assert/strict';
import {bookedOpening,followBookedFacts,readPositionFacts,readPositionFactsPage,requirePricedFacts} from '../dist/position-facts.js';

const context={contextId:'synthetic-context-1',effectiveOn:'2031-11-01',knownAt:'2031-11-01T12:00:00Z'};
const fact=(bindingId,revision=1)=>({tradeId:'synthetic-trade',bindingId,revision,tradeReference:'Synthetic trade',bookId:'synthetic-book',book:'Synthetic book',
  instrumentType:'ppa',marketLabel:null,deliveryFrom:'2031-11-02T05:00:00Z',deliveryTo:'2031-11-03T06:00:00Z',bookedQuantity:'80',bookedUnit:'MW'});
const page=(positions,total,nextOffset)=>({context,asOf:'2031-11-01T00:00:00Z',positions,total,nextOffset});

test('a first page states the total being valued and refuses an inconsistent page',()=>{
  const first=readPositionFacts(page([fact('first')],2,1),1);
  assert.deepEqual([first.total,first.positions],[2,[fact('first')]]);
  assert.equal(readPositionFacts(page([],0,null),64).total,0);
  // A wrong cursor either way, an empty page of a selection that holds positions, a repeated binding, and more than the limit.
  for(const [wrong,limit] of [[page([fact('first')],2,null),64],[page([fact('first')],1,1),64],[page([],2,0),64],[page([fact('first'),fact('first')],2,null),64],[page([fact('first'),fact('second')],3,2),1]])
    assert.throws(()=>readPositionFacts(wrong,limit),/inconsistent page/);
});

test('a later page continues from its offset, and its cursor is checked from there',()=>{
  const later=readPositionFactsPage(page([fact('third')],4,3),1,2);
  assert.deepEqual([later.total,later.nextOffset,later.positions],[4,3,[fact('third')]]);
  assert.equal(readPositionFactsPage(page([fact('last')],4,null),64,3).nextOffset,null);
  for(const [wrong,offset] of [[page([fact('third')],4,1),2],[page([fact('third')],4,null),2],[page([fact('a'),fact('b')],3,null),2],[page([],4,null),2]])
    assert.throws(()=>readPositionFactsPage(wrong,64,offset),/inconsistent page/,JSON.stringify(wrong));
  assert.throws(()=>readPositionFactsPage(page([fact('a')],4,3),64,-1),/inconsistent page/);
});

test('current priced results may advance knowledge only while preserving all booked bindings',()=>{
  const facts=readPositionFacts(page([fact('first')],2,1),1);
  const priced={context:{...context,contextId:'synthetic-context-2'},asOf:facts.asOf,holdings:[fact('first'),fact('second')]};
  assert.doesNotThrow(()=>requirePricedFacts(facts,priced,false));
  assert.throws(()=>requirePricedFacts(facts,priced,true),/inconsistent page/);
  assert.throws(()=>requirePricedFacts(facts,{...priced,holdings:[fact('first',2),fact('second')]},false),/positions changed/);
  assert.throws(()=>requirePricedFacts(facts,{...priced,holdings:[fact('first')]},false),/positions changed/);
  assert.throws(()=>requirePricedFacts(facts,{...priced,holdings:[fact('first'),fact('first')]},false),/positions changed/);
});

test('a historical complete response retains the exact fact context and as-of instant',()=>{
  const facts=readPositionFacts(page([fact('first')],1,null),64);
  const priced={context,asOf:facts.asOf,holdings:[fact('first')]};
  assert.doesNotThrow(()=>requirePricedFacts(facts,priced,true));
  assert.throws(()=>requirePricedFacts(facts,{...priced,context:{...context,knownAt:'2031-11-01T13:00:00Z'}},true),/inconsistent page/);
  assert.throws(()=>requirePricedFacts(facts,{...priced,asOf:'2031-11-02T00:00:00Z'},false),/inconsistent page/);
});

test('physical gas shares mixed fact pages',()=>{
 const gas={...fact('gas-instrument'),tradeId:'gas-trade',instrumentType:'physical_gas',bookedQuantity:null,bookedUnit:null};
 assert.deepEqual(readPositionFacts(page([fact('ppa-binding'),gas],2,null),2).positions,[fact('ppa-binding'),gas]);
});

test('Park and loan fact pages preserve the agreement principal and exact product identity',()=>{
 const agreement={...fact('service-instrument'),tradeId:'service-trade',instrumentType:'physical_gas_park_loan',bookedQuantity:'720',bookedUnit:'MMBtu'};
 assert.deepEqual(readPositionFacts(page([agreement],1,null),1).positions,[agreement]);
});

test('physical crude keeps its exact total-volume facts in mixed position pages',()=>{
 const crude={...fact('crude-instrument'),tradeId:'crude-trade',instrumentType:'physical_crude',bookedQuantity:'1000',bookedUnit:'bbl'};
 assert.deepEqual(readPositionFacts(page([fact('ppa-binding'),crude],2,null),2).positions,[fact('ppa-binding'),crude]);
});
test('additional booked fact pages preserve one exact context and reject overlaps or changed totals',async()=>{
 const {appendPositionFacts}=await import('../dist/position-facts.js');
 const p=id=>({tradeId:id,bindingId:id,tradeReference:id,bookId:'book',book:'Book',revision:1,instrumentType:'physical_crude',marketLabel:null,deliveryFrom:null,deliveryTo:null,bookedQuantity:'1',bookedUnit:'bbl'});
 const first={context:{contextId:'retained',effectiveOn:'2030-01-01',knownAt:'2030-01-02T00:00:00Z'},asOf:'2030-01-01T00:00:00Z',positions:[p('a'),p('b')],total:3,nextOffset:2};
 const next={...first,positions:[p('c')],nextOffset:null};
 const all=appendPositionFacts(first,next,2);assert.deepEqual(all.positions.map(p=>p.tradeId),['a','b','c']);assert.equal(all.nextOffset,null);
 for(const changed of [{...next,total:4,nextOffset:3},{...next,context:{...next.context,contextId:'other'}},{...next,positions:[p('a')]},{...next,asOf:'2030-01-02T00:00:00Z'}])assert.throws(()=>appendPositionFacts(first,changed,2));
 assert.throws(()=>appendPositionFacts(all,next,2));
});

test('custody keeps its retained subtype and custody quantity in mixed fact pages',()=>{
 const custody={...fact('custody-agreement'),instrumentType:'physical_gas_park_custody',bookedQuantity:'720',bookedUnit:'MMBtu'};
 assert.deepEqual(readPositionFacts(page([custody],1,null),1).positions,[custody]);
});

// D512: a read that follows a booking reads at most a bounded number of pages for its trade, and never keeps the selection whole.
const traded=(trade,binding)=>({...fact(binding),tradeId:trade});
// The selection's positions in pages of `size`, the booked trade's bindings at the positions `at` names.
const pages=(total,size,trade,...at)=>Array.from({length:Math.ceil(total/size)},(_,p)=>{
 const positions=Array.from({length:Math.min(size,total-p*size)},(_,i)=>at.includes(p*size+i)?traded(trade,'booked-'+at.indexOf(p*size+i)):traded('other-'+(p*size+i),'binding-'+(p*size+i)));
 return page(positions,total,(p+1)*size<total?(p+1)*size:null);});
async function follow(total,at,limit=2,most=3){
 const positions=[at].flat(),all=pages(total,limit,'booked-trade',...positions),asked=[];
 const booking={tradeId:'booked-trade',bindingIds:positions.map((_,i)=>'booked-'+i)};
 const result=await followBookedFacts(readPositionFacts(all[0],limit),booking,most,limit,async offset=>{asked.push(offset);return all[offset/limit];});
 return {...result,asked};
}
test('a booked trade on a later page is followed until its page, and no further',async()=>{
 const found=await follow(10,3);
 assert.equal(found.state,'shown');assert.deepEqual(found.asked,[2]);
 assert.deepEqual(found.facts.positions.map(p=>p.tradeId).slice(-2),['other-2','booked-trade']);assert.equal(found.facts.nextOffset,4);
});
test('a booked trade past the bounded pages is not followed further, and only the first page is kept',async()=>{
 const beyond=await follow(10,8);
 assert.equal(beyond.state,'beyond');assert.deepEqual(beyond.asked,[2,4],'three pages in all, the first included');
 assert.deepEqual(beyond.facts.positions.map(p=>p.tradeId),['other-0','other-1']);assert.equal(beyond.facts.nextOffset,2);assert.equal(beyond.facts.total,10);
});
test('a selection that ends without the booked trade says so, keeping the first page',async()=>{
 const absent=await follow(4,99);
 assert.equal(absent.state,'absent');assert.deepEqual(absent.asked,[2]);
 assert.deepEqual(absent.facts.positions.map(p=>p.tradeId),['other-0','other-1']);assert.equal(absent.facts.nextOffset,2);
});
test('a booked trade is followed until every binding its receipt names is read, however its bindings fall across pages',async()=>{
 const split=await follow(10,[1,2]);
 assert.equal(split.state,'shown');assert.deepEqual(split.asked,[2]);
 assert.deepEqual(split.facts.positions.filter(p=>p.tradeId==='booked-trade').map(p=>p.bindingId),['booked-0','booked-1']);
 const cut=await follow(10,[1,2],2,1);
 assert.equal(cut.state,'beyond','a binding past the bounded pages leaves the trade not followed');assert.deepEqual(cut.asked,[]);
});

// D512: what the page does with the booked trade once its facts are read.
const receipt=(...bindingIds)=>({tradeId:'synthetic-trade',revision:2,bindingIds});
const shown=(...bindings)=>({state:'shown',facts:page([traded('another-trade','other'),...bindings.map(b=>fact(b,2))],bindings.length+1,null)});
const notRead='Trade synthetic-trade is saved at revision 2. It is not among the rows read so far. If it is in this view\'s selected books, it appears when the Blotter\'s values are read.';
test('a booking opens the one position its receipt names, from its booked facts',()=>{
 assert.deepEqual(bookedOpening(receipt('named'),shown('named'),'trades'),{position:fact('named',2)});
});
test('a booking holding several positions asks for one, though one of them is the first read',()=>{
 for(const found of [shown('first','second'),shown('first')])
  assert.deepEqual(bookedOpening(receipt('first','second'),found,'trades'),{notice:'Trade Synthetic trade is saved at revision 2. It holds 2 positions: choose one among its booked rows to open its terms.'});
});
test('a booking whose trade is not among the facts read, or is in a pivot, says so and opens nothing',()=>{
 for(const state of ['beyond','absent'])assert.deepEqual(bookedOpening(receipt('named'),{state,facts:page([traded('another-trade','other')],1,null)},'trades'),{notice:notRead});
 assert.deepEqual(bookedOpening(receipt('named'),shown('named'),'pivot'),{notice:'Trade Synthetic trade is saved at revision 2. Its terms open from the Individual trades view.'});
});
test('a booking that leaves the trade no positions says so, and reads no page of facts for it',async()=>{
 for(const found of [shown(),{state:'absent',facts:page([],0,null)}])
  assert.deepEqual(bookedOpening(receipt(),found,'trades'),{notice:'Trade synthetic-trade is saved at revision 2. It holds no positions.'});
 const none=await follow(10,[]);
 assert.deepEqual(none.asked,[],'no page past the first is read');assert.deepEqual(none.facts.positions.map(p=>p.tradeId),['other-0','other-1']);
});
