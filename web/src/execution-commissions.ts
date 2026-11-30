import {minus} from './desk-model.js';

// D489: a revision's broker commissions as the backend determined them. Amounts, dates and reasons are the backend's;
// this module only words them.
export type CommissionReason='no_broker_recorded'|'no_schedule_row'|'position_effect_missing'|'notional_unavailable'|'event_booked_future';
export type Commission={kind:'clearing_commission'|'execution_commission';status:'determined'|'unassessed'|'undetermined';reason:CommissionReason|null;
 exactAmount:string|null;amount:string|null;currency:string|null;currencyDisplay:string|null;paymentDate:string|null;
 row:{id:string;revision:number;basis:string;rate:string}|null;cash:string|null;recordedAt:string|null};

const kinds={clearing_commission:'Clearing commission',execution_commission:'Execution commission'} as const;
const reasons:Record<CommissionReason,string>={no_broker_recorded:'no broker is recorded on this revision',
 no_schedule_row:'no commission row covers its trade date',position_effect_missing:'its round-turn row needs an open or close position effect',
 notional_unavailable:'its per-notional row needs a positive notional in the row\'s currency',
 event_booked_future:'an option event booked this future; exercise and assignment fees are not supported'};

/** One row per commission: a determined amount with its currency and due date, or why it is unassessed. */
export function commissionRows(list:readonly Commission[]):[string,string][]{
 return list.map(c=>[kinds[c.kind],c.status==='determined'
  ?`${minus(c.amount!)} ${c.currencyDisplay??c.currency} · due ${c.paymentDate}${c.cash?'':' · no cash'}`
  :c.status==='undetermined'?'Not yet determined':`Unassessed · ${reasons[c.reason!]}`]);
}

/** Whether Determine commissions could settle a fee: one not yet determined, or left unassessed because no row covered it. */
export const determinable=(list:readonly Commission[]|undefined)=>!!list?.some(c=>c.status==='undetermined'||c.status==='unassessed'&&c.reason==='no_schedule_row');
