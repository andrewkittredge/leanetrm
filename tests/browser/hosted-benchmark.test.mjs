import test from 'node:test';
import assert from 'node:assert/strict';
import {admitRequest,journeyTimings,readSummary,settledAfterPaint} from '../../tools/hosted-benchmark-contract.mjs';

const origin='https://workspace.example';
const request=(path,method='GET',body)=>({url:origin+path,method,postData:body===undefined?undefined:JSON.stringify(body)});

test('hosted diagnostics admit sign-in and named reads without admitting business writes',()=>{
 for(const item of [request('/auth'),request('/auth/login','POST'),request('/api/bootstrap'),request('/api/workspace/navigation'),request('/api/ppa/preview','POST'),request('/api/trading/workspace/stream','POST'),request('/api/async-reads','POST',{operation:'curve.evaluate.v1'})])
  assert.equal(admitRequest(origin,item),true,item.url);
 for(const path of ['/api/date-schedules/context','/api/market/dates','/api/market/last-closes','/api/market/input-curve-shapes','/api/trading/changes',
  '/api/tickets/description','/api/tickets/choices','/api/tickets/lookup','/api/swaps/observation-options','/api/crude/references','/api/crude/directory','/api/lng/references','/api/lng/directory'])
  assert.equal(admitRequest(origin,request(path,'POST')),true,path);
 for(const item of [request('/api/ppa/book','POST'),request('/api/ppa/amend','POST'),request('/api/tickets/book','POST'),request('/api/crude/book','POST'),request('/api/lng/book','POST'),request('/api/market/closes/capture-live','POST'),request('/api/portfolio/risk/jobs','POST'),request('/auth/claim','POST'),request('/api/async-reads','POST',{operation:'trade.book.v1'}),request('/api/async-reads','POST'),request('/api/ppa/preview','DELETE'),request('/api/ppa/preview/','POST')])
  assert.equal(admitRequest(origin,item),false,item.url);
});

test('diagnostics reject another origin, credentials in URLs and encoded route aliases',()=>{
 for(const url of ['https://elsewhere.example/api/bootstrap','https://name:secret@workspace.example/api/bootstrap','http://workspace.example/api/bootstrap',origin+'/api/ppa/%62ook',origin+'/api/ppa/preview?redirect=https://elsewhere.example'])
  assert.equal(admitRequest(origin,{url,method:'POST'}),false,url);
});

test('a hosted PPA preview may load its schedule detail without allowing a booking',()=>{
 assert.equal(admitRequest(origin,request('/api/ppa/inspect','POST')),true);
 for(const path of ['/api/ppa/book','/api/ppa/amend','/api/ppa/terminate'])
  assert.equal(admitRequest(origin,request(path,'POST')),false,path);
});

test('fresh-login timing retains startup and navigation and refuses incomplete grids',()=>{
 const marks={loginSubmitted:100,workspaceReady:400,blotterClicked:420,firstFacts:500,streamComplete:1300,gridPainted:1500,expectedRows:7,installedRows:7};
 assert.deepEqual(journeyTimings(marks),{loginToWorkspaceMs:300,workspaceToBlotterClickMs:20,blotterToFactsMs:80,blotterToStreamCompleteMs:880,streamCompleteToPaintMs:200,blotterToPaintMs:1080,loginToBlotterPaintMs:1400});
 for(const changes of [{installedRows:6},{gridPainted:null},{gridPainted:1200},{loginSubmitted:NaN},{workspaceReady:90},{expectedRows:null}])
  assert.throws(()=>journeyTimings({...marks,...changes}));
});

test('reports keep counts and measured work without retaining trade data or credentials',()=>{
 const summary=readSummary({holdings:[{instrumentType:'PpaInstrument',contractId:'private-contract',tradeId:'private-trade',price:'123',counterparty:'private-name'},{instrumentType:'PpaInstrument',contractId:'private-contract',tradeId:'another-trade'}],work:{rowEvaluations:42,unitValuations:1},measurement:{readsAndPreparationSeconds:.4},password:'private-secret'});
 assert.deepEqual(summary,{positions:2,uniqueContracts:{PpaInstrument:1},work:{rowEvaluations:42,unitValuations:1},measurement:{readsAndPreparationSeconds:.4}});
 assert.doesNotMatch(JSON.stringify(summary),/private-|another-trade/);
 assert.deepEqual(readSummary({blotter:{evaluatedContracts:3,work:{swapTrades:5,swapValuations:4,supplementalMarketLoads:1},holdings:[]}}),
  {blotter:{evaluatedContracts:3,positions:0,uniqueContracts:{},work:{swapTrades:5,swapValuations:4,supplementalMarketLoads:1}}});
});

test('an asynchronous read admitted during paint keeps the screen unsettled',async()=>{
 let logicalPending=false,quiet=true;
 const ready=()=>!logicalPending&&quiet;
 assert.equal(await settledAfterPaint(ready,async()=>{logicalPending=true;}),false,'a completed 202 transport is not a completed calculation');
 logicalPending=false;
 assert.equal(await settledAfterPaint(ready,async()=>{quiet=false;}),false,'a new completed request restarts the quiet interval');
 quiet=true;
 assert.equal(await settledAfterPaint(ready,async()=>{}),true);
});
