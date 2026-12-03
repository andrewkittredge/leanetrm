import test from 'node:test';
import assert from 'node:assert/strict';
import {waitWhileHeld} from '../dist/held-values.js';

// D517: values a booking's read has brought wait while something holds them, and the page says what holds them now.
async function waits(holds,current=()=>true){
 const shown=[];let at=0;
 await waitWhileHeld(()=>holds[at],reason=>shown.push(reason),async reason=>{while(holds[at]===reason)at++;},current);
 return shown;
}
test('the page says each hold in turn, as one gives way to another, until nothing holds the values',async()=>{
 assert.deepEqual(await waits(['the open dialog','the open dialog','the edits in the details',undefined]),['the open dialog','the edits in the details']);
 assert.deepEqual(await waits([undefined]),[],'values nothing holds do not wait');
});
test('a read that is no longer current stops waiting and says nothing more',async()=>{
 let current=true;
 const shown=[];
 await waitWhileHeld(()=>'the open dialog',reason=>shown.push(reason),async()=>{current=false;},()=>current);
 assert.deepEqual(shown,['the open dialog']);
});
