import test from 'node:test';
import assert from 'node:assert/strict';
import {commissionRows,determinable} from '../dist/execution-commissions.js';
import {brokerRows} from '../dist/execution-brokers.js';

const fee=(status,reason)=>({kind:'clearing_commission',status,reason});

test('Determine commissions is offered for a fee not yet determined or one no row covered',()=>{
 assert.equal(determinable([fee('unassessed','no_schedule_row')]),true);
 assert.equal(determinable([fee('undetermined',null)]),true);
 for(const reason of ['position_effect_missing','notional_unavailable','no_broker_recorded','event_booked_future'])assert.equal(determinable([fee('unassessed',reason)]),false,reason);
 assert.equal(determinable([fee('determined',null)]),false);
 assert.equal(determinable(undefined),false);
});

test('a per-notional fee without a positive notional in its row\'s currency says why it is unassessed',()=>{
 assert.deepEqual(commissionRows([fee('unassessed','notional_unavailable')]),
  [['Clearing commission','Unassessed · its per-notional row needs a positive notional in the row\'s currency']]);
});


test('retained broker detail names are readable while their exact references stay unchanged',()=>{
 const state={clearingBroker:{id:'clearing',revision:1,code:'clearing_code',name:'Clearing_broker'},
  executingBroker:{id:'executing',revision:2,code:'executing_code',name:'Executing_broker'},positionEffect:'open'};
 const retained=structuredClone(state);
 assert.deepEqual(brokerRows(state),[['Clearing broker','Clearing Broker'],['Executing broker','Executing Broker'],['Position effect','Open']]);
 assert.deepEqual(state,retained);
});
