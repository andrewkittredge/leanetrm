/**
 * Waits while something on the page holds a read's values back (D516), showing what holds them as one hold gives way to another, until
 * nothing does or the read is no longer current. `changed` resolves once the hold it is given has changed or ended.
 */
export async function waitWhileHeld(held:()=>string|undefined,show:(reason:string)=>void,changed:(reason:string)=>Promise<void>,current:()=>boolean):Promise<void>{
 for(let reason=held();current()&&reason;reason=held()){show(reason);await changed(reason);}
}
