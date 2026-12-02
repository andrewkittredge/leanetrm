import test from 'node:test';
import assert from 'node:assert/strict';
import {showReadContext} from '../dist/read-context-label.js';

test('the header shows its knowledge cutoff to the second, keeps it exactly, and clears both together',()=>{
 const label={textContent:'',dataset:{}};
 showReadContext(label,{asOf:'2031-11-01T17:00:00Z',knownAt:'2031-11-01T17:04:05.123456Z',zone:'UTC'});
 assert.match(label.textContent,/^As of .* · knowledge cutoff .*5:04:05/);
 assert.equal(label.dataset.knownAt,'2031-11-01T17:04:05.123456Z');
 const first=label.textContent;showReadContext(label,{asOf:'2031-11-01T17:00:00Z',knownAt:'2031-11-01T17:04:06Z',zone:'UTC'});
 assert.notEqual(label.textContent,first,'two cutoffs in one minute read as two');
 showReadContext(label,null);
 assert.deepEqual([label.textContent,'knownAt' in label.dataset],['',false]);
});
