// Read-only hosted diagnostics have a separate admission policy. The synthetic
// browser fixture's ownership checks are deliberately unchanged.
const posts=new Set([
 '/auth/login','/api/logout','/api/workspace/view/close','/api/amounts/display','/api/time/inspect','/api/date-schedules/context',
 '/api/async-reads/channels','/api/async-reads/cancel','/api/market/context','/api/market/current',
 '/api/market/closes/history','/api/market/dates','/api/market/last-closes','/api/evaluate','/api/history','/api/market/curve-shapes','/api/market/input-curve-shapes',
 '/api/trading/directory','/api/trading/positions','/api/trading/freshness','/api/trading/changes','/api/trading/workspace',
 '/api/trading/workspace/stream','/api/trading/blotter','/api/trade-formats/read',
 '/api/futures/catalog','/api/futures/editor','/api/futures/price',
 '/api/swaps/catalog','/api/swaps/editor','/api/swaps/price','/api/swaps/observation-options',
 '/api/options/catalog','/api/options/listings','/api/options/strategy/setup','/api/options/strategy/analyze',
 '/api/ppa/catalog','/api/ppa/directory','/api/ppa/editor','/api/ppa/validate','/api/ppa/preview','/api/ppa/inspect','/api/ppa/break-even',
 '/api/gas/catalog','/api/gas/composition/editor','/api/crude/catalog','/api/crude/references','/api/crude/directory','/api/lng/catalog','/api/lng/references','/api/lng/directory',
 '/api/rec/trades/catalog','/api/heat-rate-calls/catalog','/api/gas-storage/catalog',
 '/api/tickets/catalog','/api/tickets/description','/api/tickets/choices','/api/tickets/lookup','/api/tickets/preview',
 '/api/interval-curves/catalog','/api/interval-curves/values',
]);
const operations=new Set([
 'curve.evaluate.v1','curve.history.v1','curve.shapes.v1','trading.directory.v1','trading.freshness.v1',
 'trading.positions.v1','trading.workspace.v1','trading.blotter.v1','futures.editor.v1','swaps.editor.v1',
 'options.strategy.analyze.v1',
]);

export function admitRequest(origin,request){
 let url;try{url=new URL(request.url);}catch{return false;}
 if(url.origin!==origin||url.protocol!=='https:'||url.username||url.password||url.pathname.includes('%'))return false;
 if(['GET','HEAD'].includes(request.method))return true;
 if(request.method!=='POST'||url.search||url.hash)return false;
 if(url.pathname==='/api/async-reads'){
  try{return operations.has(JSON.parse(request.postData).operation);}catch{return false;}
 }
 return posts.has(url.pathname);
}

export function journeyTimings(m){
 const ordered=['loginSubmitted','workspaceReady','blotterClicked','firstFacts','streamComplete','gridPainted'];
 if(ordered.some(k=>!Number.isFinite(m[k]))||ordered.some((k,i)=>i>0&&m[k]<m[ordered[i-1]])||
  !Number.isSafeInteger(m.expectedRows)||m.expectedRows<0||m.installedRows!==m.expectedRows)
  throw Error('The complete login-to-grid journey has not been verified.');
 return {loginToWorkspaceMs:m.workspaceReady-m.loginSubmitted,workspaceToBlotterClickMs:m.blotterClicked-m.workspaceReady,
  blotterToFactsMs:m.firstFacts-m.blotterClicked,blotterToStreamCompleteMs:m.streamComplete-m.blotterClicked,
  streamCompleteToPaintMs:m.gridPainted-m.streamComplete,blotterToPaintMs:m.gridPainted-m.blotterClicked,
  loginToBlotterPaintMs:m.gridPainted-m.loginSubmitted};
}

export async function settledAfterPaint(ready,paint){
 if(!ready())return false;
 await paint();
 return ready();
}

const workKeys=['rowEvaluations','graphEvaluatedNodes','graphReusedReads','uniqueSideCalculations','unitValuations','reusedUnitValues','seriesValidations','seriesSelections','swapTrades','swapValuations','supplementalMarketLoads'];
const measurementKeys=['admissionAndDefinitionReadsSeconds','readsAndPreparationSeconds','valuationAndConstructionSeconds','throughResultConstructionSeconds','allocatedBytes','peakWorkingSetBytes'];
const numbers=(object,keys)=>Object.fromEntries(keys.filter(key=>Number.isFinite(object?.[key])).map(key=>[key,object[key]]));
export function readSummary(value){
 const result={};
 if(Number.isSafeInteger(value?.evaluatedContracts))result.evaluatedContracts=value.evaluatedContracts;
 if(Array.isArray(value?.holdings)){
  result.positions=value.holdings.length;
  const kinds=new Map();
  for(const row of value.holdings){
   if(typeof row.instrumentType!=='string'||typeof row.contractId!=='string')continue;
   if(!kinds.has(row.instrumentType))kinds.set(row.instrumentType,new Set());
   kinds.get(row.instrumentType).add(row.contractId);
  }
  result.uniqueContracts=Object.fromEntries([...kinds].map(([kind,ids])=>[kind,ids.size]));
 }
 if(value?.work)result.work=numbers(value.work,workKeys);
 if(value?.measurement)result.measurement=numbers(value.measurement,measurementKeys);
 if(value?.blotter)result.blotter=readSummary(value.blotter);
 return result;
}
