// Observe the actual catalog cutoff without changing the response or the clock.
export async function observeCatalogClock(evaluate,path){
 await evaluate(`window.catalogKnownAt=null;{const original=window.fetch;window.fetch=async(...args)=>{
  const response=await original(...args);
  if(String(args[0])===${JSON.stringify(path)}&&response.ok)window.catalogKnownAt=(await response.clone().json()).knownAt;
  return response;
 };}`);
}

function matchesKnownAt(input,instant,zone){
 if(!instant||input.type!=='datetime-local')return false;
 const parts=new Intl.DateTimeFormat('en-US',{timeZone:zone,year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'}).formatToParts(new Date(instant));
 const part=name=>Number(parts.find(p=>p.type===name).value);
 return input.valueAsNumber===Date.UTC(part('year'),part('month')-1,part('day'),part('hour'),part('minute'),part('second'));
}

// datetime-local's numeric value is the local wall time represented on a UTC axis.
export const knownAtAssertion=(input,instant,zone)=>`(${matchesKnownAt})(${input},${instant},${JSON.stringify(zone)})`;

// Independent display oracle for fixture instants whose seconds are zero.
export const profileMinuteLabel=instant=>`new Intl.DateTimeFormat('en',{timeZone:document.querySelector('[data-user-time-zone]').textContent,year:'numeric',month:'short',day:'numeric',hour:'numeric',minute:'2-digit',timeZoneName:'short'}).format(new Date(${instant}))`;

// Native fixtures retain instants; a person enters their wall time in the zone
// explicitly shown beside the control. Date-only and other fields stay literal.
export async function setProfileValue({evaluate,set},selector,value){
 if(typeof value==='string'&&/^\d{4}-\d{2}-\d{2}T.*Z$/.test(value)){
  value=await evaluate(`(()=>{const input=document.querySelector(${JSON.stringify(selector)}),value=${JSON.stringify(value)};
   if(input.type!=='datetime-local')return value;
   const zone=input.parentElement.querySelector('[data-user-time-zone]')?.textContent;
   if(!zone)throw Error('The instant control must identify its profile timezone.');
   const parts=new Intl.DateTimeFormat('en-CA',{timeZone:zone,year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'}).formatToParts(new Date(value)),part=name=>parts.find(p=>p.type===name).value;
   return part('year')+'-'+part('month')+'-'+part('day')+'T'+part('hour')+':'+part('minute')+':'+part('second');
  })()`);
 }
 await set(selector,value);
}
