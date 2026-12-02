// What the browser recalculates while a page expression runs, read from the page's own trace: how many elements each style
// recalculation restyles, and the node each layout starts from. A change to one part of a page should restyle and lay out that
// part. A stylesheet the browser can invalidate only page-wide, or a measured element whose size depends on the page around it,
// instead makes every row a grid draws recalculate the whole page, which holds the page busy for seconds.
export async function recalculations({command,evaluate,listen},expression){
  const restyled=[],layoutRoots=[];let completed;const complete=new Promise(resolve=>completed=resolve);
  const stop=listen(message=>{
    if(message.method==='Tracing.tracingComplete')completed();
    if(message.method!=='Tracing.dataCollected')return;
    for(const event of message.params.value){
      if(event.ph!=='X')continue;
      if(event.name==='UpdateLayoutTree')restyled.push(event.args.elementCount);
      if(event.name==='Layout')layoutRoots.push(...(event.args.endData?.layoutRoots??[]).map(root=>root.nodeId));
    }
  });
  try{
    await command('Tracing.start',{traceConfig:{includedCategories:['devtools.timeline']},transferMode:'ReportEvents'});
    // A trace that started is ended, and its data received, even when the expression fails.
    try{await evaluate(expression);}finally{await command('Tracing.end');await complete;}
  }finally{stop();}
  if(!restyled.length||!layoutRoots.length)throw Error('The expression recalculated no style or no layout, so it cannot show how much of the page a change recalculates.');
  return {restyled,layoutRoots};
}

// Whether each traced node lies within the element `selector` names.
export async function within({command},nodes,selector){
  const objectGroup='traced-nodes',answers=[];
  try{
    for(const backendNodeId of nodes){
      const {object}=await command('DOM.resolveNode',{backendNodeId,objectGroup});
      const {result}=await command('Runtime.callFunctionOn',{objectId:object.objectId,returnByValue:true,arguments:[{value:selector}],
        functionDeclaration:'function(selector){return !!document.querySelector(selector)?.contains(this);}'});
      answers.push(result.value);
    }
  }finally{await command('Runtime.releaseObjectGroup',{objectGroup});}
  return answers;
}
