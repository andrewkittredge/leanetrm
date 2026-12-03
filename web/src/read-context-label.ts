import {displayInstant} from './market-view.js';

/**
 * The page header's read context: the As of instant of the read on screen and its knowledge cutoff, which shows its seconds because
 * two reads can share a minute, with the exact cutoff kept on the label; or nothing, which clears both.
 */
export function showReadContext(label:HTMLElement,read:{asOf:string;knownAt:string;zone:string}|null){
 if(!read){label.textContent='';delete label.dataset.knownAt;return;}
 label.textContent=`As of ${displayInstant(read.asOf,read.zone)} · knowledge cutoff ${displayInstant(read.knownAt,read.zone,true)}`;
 label.dataset.knownAt=read.knownAt;
}
