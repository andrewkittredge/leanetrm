import test from 'node:test';
import assert from 'node:assert/strict';
import {suggestedEntry,swingSplitTerms} from '../dist/gas-swing-split.js';

const cut={periodFrom:'2041-01-01',periodThrough:'2041-01-31',keptDays:15,periodDays:31,limitPeriod:'delivery_month',totalBasis:'per_period_v1',
 totalMinimum:'29000',totalMaximum:'32000',changeCount:10};
const read={cut,kept:['totalMinimum','totalMaximum','changeCount'],successor:['totalMaximum','changeCount'],
 suggestion:{kept:{totalMinimum:'14032.258064516129032258',totalMaximum:'15483.870967741935483871'},
  successor:{totalMinimum:'14967.741935483870967742',totalMaximum:'16516.129032258064516129'},belowStep:[]}};

test('nothing is stated when the effective day cuts no coupled swing period',()=>{
 assert.deepEqual(swingSplitTerms(null,{kept:{changeCount:'3'},successor:{}}),{});
 assert.deepEqual(swingSplitTerms({cut:null,kept:[],successor:[],suggestion:null},{kept:{changeCount:'3'},successor:{}}),{});
});

test('the split sends the cut period and only the entered fields each binding states',()=>{
 assert.deepEqual(swingSplitTerms(read,{kept:{totalMinimum:'14000',changeCount:'',totalMaximum:'16500'},successor:{totalMinimum:'1',changeCount:'7'}}),
  {swingSplit:{periodFrom:'2041-01-01',kept:{totalMinimum:'14000',totalMaximum:'16500'},successor:{changeCount:'7'}}});
 assert.deepEqual(swingSplitTerms({...read,successor:[]},{kept:{changeCount:'3'},successor:{changeCount:'7'}}),
  {swingSplit:{periodFrom:'2041-01-01',kept:{changeCount:'3'},successor:undefined}});
});

test('the suggestion fills the shown totals as the backend gave them and leaves changed days as typed',()=>{
 assert.deepEqual(suggestedEntry(read,{kept:{changeCount:'3',totalMinimum:'1'},successor:{}}),
  {kept:{changeCount:'3',totalMinimum:'14032.258064516129032258',totalMaximum:'15483.870967741935483871'},
   successor:{totalMaximum:'16516.129032258064516129'}});
});

test('a successor share the backend does not suggest is left as typed',()=>{
 assert.deepEqual(suggestedEntry({...read,suggestion:{kept:read.suggestion.kept,successor:null}},{kept:{},successor:{totalMaximum:'2'}}),
  {kept:{totalMinimum:'14032.258064516129032258',totalMaximum:'15483.870967741935483871'},successor:{totalMaximum:'2'}});
});

test('a side whose suggested totals would span less than one planning step is left as typed',()=>{
 assert.deepEqual(suggestedEntry({...read,suggestion:{kept:null,successor:null,belowStep:['kept','successor']}},{kept:{totalMinimum:'1'},successor:{}}),
  {kept:{totalMinimum:'1'},successor:{}});
});
