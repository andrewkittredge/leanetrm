import {node} from './risk-report-elements.js';
import {amountText} from './amount-display.js';
import {compareDecimalStrings} from './analytics-model.js';

/** The trading P&L report as the backend states it. An amount is exact text; its display text is the backend's too. */
export type Currency={code:string;revision:{catalogId:string;revisionId:string}};
export type Money={amount:string;currency:Currency};
// A Greek effect none of whose estimates is available has no amount; unavailableEstimates counts the missing ones.
export type GreekEffect={amount:Money|null;unavailableEstimates:number};
export type Step=GreekEffect&{label:string;kind:'greek'|'residual'|'cash'|'adjustment';start:Money;end:Money};
// What opening Greeks explain has no amount when none of the estimates is available; unavailableEstimates counts the missing ones.
export type Values={openingUnassessedDays?:number;closingUnassessedDays?:number;incomplete?:boolean;openingValue:Money;closingValue:Money;valueMovement:Money;cash:Money;priorCash:Money;transfers:Money;economicPnl:Money;
 /** Commission payments recognized between the dates, apart from economic P&L (D496). A report saved before D496 states none. */
 commissions?:Money;explained:Money|null;residual:Money;
 unavailableEstimates:number};
// A price factor of the opening holdings. It has no closing price, and so no change, when the closing endpoint states none.
export type Factor={unit:{currency:Currency;quantity:Currency;multiplier:string};unitLabel:string;axis:string;label:string;priceTick:string;opening:{price:string};closing:{price:string}|null;change:{price:string}|null;unavailableReason:string|null};
export type Contribution={formula:string;measure?:string;label:string;axes:string[];amount:Money|null;unavailableReason:string|null};
export type VolatilityFactor={axis:string;label:string;seriesCode:string;productCode:string;basis:string;measure:string;dynamics:string;
 opening:{volatility:string;futures:string};closing:{volatility:string;futures?:string}|null;smileSlide:string|null;change:{volatility:string}|null;unavailableReason:string|null};
export type MissingAssessment={sourceSlot:number;day:string;owner:string;ownerOrdinal:number;reason:string};
export type Position={position:{tradeId:string;bindingId:string;bookId:string};tradeReference:string|null;instrumentReference:string|null;state:string;values:Values;
 openingMissingAssessments?:MissingAssessment[];closingMissingAssessments?:MissingAssessment[];contributions:Contribution[]};
export type Total={currency:Currency;currencyLabel:string;values:Values;bridge:Step[];factorEffects:{axis:string;delta:GreekEffect;gamma:GreekEffect}[];
 volatilityFactorEffects?:{axis:string;vega:GreekEffect}[];greekCoverage:string};
// A date a report compares. A recorded close states its convention and the business day it closes; a working snapshot, and a
// report saved before closes were stated, states neither.
export type Endpoint={at:string;context:{knownAt:string};close?:{session:string;name:string;businessDate:string}|null};
// The calendar clock one calendar day was counted on: the rule's code, what it is (its IANA zone, or its offset from UTC), and
// whose it is: the prior close's convention, by name, or the request's.
export type CalendarClock={source:string;name:string|null;rule:{code:string};zone:string};
export type CommissionAssessment={tradeId:string;bookId:string;revision:number;state:{kind:string;status:string;reason:string|null}};
export type CommissionBridge={openingComplete:boolean;closingComplete:boolean;openingAssessments:CommissionAssessment[];closingAssessments:CommissionAssessment[];
 rows:{bookId:string;currency:Currency;openingUnpaid:Money;restatedOpeningUnpaid:Money;priorKnowledgeAdjustment:Money;periodDeterminations:Money;periodReversals:Money;
  periodPayments:Money;closingUnpaid:Money;openingPaid:Money;restatedOpeningPaid:Money;closingPaid:Money}[]};
export type Report={id:string;version:string;scope:{books:{id:string;name:string}[];tradeSelection:string};
 volatilityDynamics?:string|null;deltaMeasure?:string|null;gammaMeasure?:string|null;mixedGammaMeasure?:string|null;vegaMeasure?:string|null;
 commissions?:CommissionBridge;
 opening:Endpoint;closing:Endpoint;
 time:{mode:string;status:string;clock?:CalendarClock|null;totals:{currency:Currency;value:Money}[]|null;partitions:{status:string;detail?:string;clock:{at:string;calendar?:{zone:string}}}[]};
 policies:{coverage:string;volatilityDynamics?:string|null;timeModes:{id:string;label:string}[]};factors:Factor[];volatilityFactors?:VolatilityFactor[];totals:Total[];positions:Position[]};
export const reportVersion='trading_pnl_report_v2';

export const isZero=(m:Money)=>compareDecimalStrings(m.amount,'0')===0;
export const sign=(m:Money)=>isZero(m)?'flat':m.amount.startsWith('-')?'loss':'gain';
export const moneyText=(m:Money)=>amountText(m.amount,'money');
/** An amount as its display text, in its sign's ink, with the exact value as its title. */
export function amount(m:Money){const text=node('span',moneyText(m));text.className='pnl-money '+sign(m);text.title=m.amount;return text;}
export const estimates=(count:number)=>`${count} ${count===1?'estimate':'estimates'}`;
/** What stands where an amount would, when there is none to show. */
export function unavailable(){const text=node('span','Unavailable');text.className='pnl-unavailable';return text;}
