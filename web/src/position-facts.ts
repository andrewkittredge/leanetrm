import {tradingInstrumentTypes,type TradingInstrumentType} from './trading-instrument-types.js';
import type {Holding} from './desk-model.js';

// Booked facts are a separate read from valuation. The Blotter can show their bounded first page while values are pending;
// the complete priced response must still describe the same booked bindings.
export type FactsContext={contextId:string;effectiveOn:string;knownAt:string};
export type PositionFact={tradeId:string;bindingId:string;revision:number;tradeReference:string;bookId:string;book:string;
  instrumentType:TradingInstrumentType;marketLabel:string|null;deliveryFrom:string|null;deliveryTo:string|null;
  bookedQuantity:string|null;bookedUnit:string|null};
export type PositionFacts={context:FactsContext;asOf:string;positions:PositionFact[];total:number;nextOffset:number|null};
const invalid='The position facts returned an inconsistent page. Refresh the Blotter.';
const changed='The booked positions changed while values were loading. Refresh the Blotter to read them together.';
const key=(position:{tradeId:string;bindingId:string})=>JSON.stringify([position.tradeId,position.bindingId]);
const sameContext=(left:FactsContext,right:FactsContext)=>left.contextId===right.contextId&&left.effectiveOn===right.effectiveOn&&left.knownAt===right.knownAt;

/** The first page of the booked positions, of at most `limit`, with the total the whole selection holds. */
export const readPositionFacts=(value:unknown,limit:number)=>readPositionFactsPage(value,limit,0);
/** The page of the booked positions from `offset`, of at most `limit`, with the total the whole selection holds. */
export function readPositionFactsPage(value:unknown,limit:number,offset:number):PositionFacts{
  const page=value as PositionFacts;
  if(!Number.isSafeInteger(offset)||offset<0||!page||typeof page.context?.contextId!=='string'||!page.context.contextId||typeof page.context.effectiveOn!=='string'||
    typeof page.context.knownAt!=='string'||typeof page.asOf!=='string'||!Array.isArray(page.positions)||
    !Number.isInteger(page.total)||page.positions.length>limit||offset+page.positions.length>page.total||
    (page.total>offset&&page.positions.length===0)||page.nextOffset!==(offset+page.positions.length<page.total?offset+page.positions.length:null))throw Error(invalid);
  for(const position of page.positions){
    if(!position||['tradeId','bindingId','tradeReference','bookId','book'].some(field=>typeof position[field as keyof PositionFact]!=='string')||
      !Number.isInteger(position.revision)||position.revision<1||!tradingInstrumentTypes.includes(position.instrumentType)||
      ['marketLabel','deliveryFrom','deliveryTo','bookedQuantity','bookedUnit'].some(field=>position[field as keyof PositionFact]!==null&&typeof position[field as keyof PositionFact]!=='string'))throw Error(invalid);
  }
  if(new Set(page.positions.map(key)).size!==page.positions.length)throw Error(invalid);
  return page;
}

export function requirePricedFacts(facts:PositionFacts,priced:{context:FactsContext;asOf:string;holdings:{tradeId:string;bindingId:string;revision:string|number}[]},historical:boolean){
  if(priced.asOf!==facts.asOf||historical&&!sameContext(facts.context,priced.context))throw Error(invalid);
  if(priced.holdings.length!==facts.total)throw Error(changed);
  const bindings=new Map(priced.holdings.map(position=>[key(position),String(position.revision)]));
  if(bindings.size!==priced.holdings.length||facts.positions.some(position=>bindings.get(key(position))!==String(position.revision)))throw Error(changed);
}


export type IndividualPosition={context:FactsContext;asOf:string;holding:Holding};
export function readSelectedPosition(value:unknown,context:FactsContext,asOf:string,selected:Pick<PositionFact,'tradeId'|'bindingId'|'revision'|'instrumentType'>):IndividualPosition{
 const response=value as IndividualPosition,holding=response?.holding;
 if(!response?.context||!sameContext(response.context,context)||response.asOf!==asOf||!holding||key(holding)!==key(selected)||
   String(holding.revision)!==String(selected.revision)||holding.instrumentType!==selected.instrumentType)
  throw Error('The individual position does not match its booked facts. Refresh the Blotter.');
 return response;
}
/** Extend the displayed facts only within the same certified read and complete selected scope. */
export function appendPositionFacts(current:PositionFacts,value:unknown,limit:number):PositionFacts{
 if(current.nextOffset===null||current.nextOffset!==current.positions.length)throw Error(invalid);
 const next=readPositionFactsPage(value,limit,current.nextOffset);
 if(!sameContext(current.context,next.context)||current.asOf!==next.asOf||current.total!==next.total)throw Error(changed);
 const positions=[...current.positions,...next.positions];
 if(new Set(positions.map(key)).size!==positions.length)throw Error(changed);
 return{...current,positions,nextOffset:next.nextOffset};
}

/**
 * Whether a view's book scope selects a book, as the backend's book scope does: no books chosen selects every book, no portfolios every
 * portfolio, and a book must pass both. A book the directory does not list for this reader is not selected.
 */
export function bookSelected(books:readonly {id:string;portfolio_id:string}[],bookId:string,scope:{bookIds:readonly string[];portfolioIds:readonly string[]}){
 const book=books.find(b=>b.id===bookId);
 return !!book&&(!scope.bookIds.length||scope.bookIds.includes(book.id))&&(!scope.portfolioIds.length||scope.portfolioIds.includes(book.portfolio_id));
}

/** How a read that follows a booking found the booked trade in its facts (D509). */
export type BookedFacts={state:'shown'|'beyond'|'absent';facts:PositionFacts};
/**
 * The facts of a read that follows a booking: further pages after the first while they do not hold the trade, `pages` pages in all at
 * most, read in the facts' order of trade reference. Facts that hold the trade are `shown` whole. Otherwise only the first page is kept, as
 * any first read keeps it (D479): `absent` when the selection ended without the trade, `beyond` when the trade may sort past the pages read.
 */
export async function followBookedFacts(first:PositionFacts,tradeId:string,pages:number,limit:number,next:(offset:number)=>Promise<unknown>):Promise<BookedFacts>{
 let facts=first;
 const holds=()=>facts.positions.some(p=>p.tradeId===tradeId);
 for(let read=1;!holds()&&facts.nextOffset!==null&&read<pages;read++)facts=appendPositionFacts(facts,await next(facts.nextOffset),limit);
 if(holds())return {state:'shown',facts};
 const state=facts.nextOffset===null?'absent':'beyond';
 return {state,facts:{...facts,positions:facts.positions.slice(0,limit),nextOffset:facts.total>limit?limit:null}};
}
