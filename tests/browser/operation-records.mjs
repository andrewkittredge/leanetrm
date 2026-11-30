// An operating consumer's records are a table (D483): a row opens its record, and the new-definition button starts a new one.
const q=JSON.stringify;
export const recordRow=(data,id)=>`[data-${data}=directory] .tabulator-row[data-row-key="${id}"]`;
/** Opens a record's row, or with no id starts a new definition, once the row or button is drawn. */
export async function openRecord({wait,click},data,id,milliseconds=60000){
  const selector=id?recordRow(data,id):`[data-${data}=new]`;
  await wait(`!!document.querySelector(${q(selector)})`,milliseconds);await click(selector,milliseconds);
}
/** The records are read and may be opened: the new-definition button is enabled. */
export const recordsReady=data=>`!!document.querySelector(${q(`[data-${data}=new]`)})&&!document.querySelector(${q(`[data-${data}=new]`)}).disabled`;
