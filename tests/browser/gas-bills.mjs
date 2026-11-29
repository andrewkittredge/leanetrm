import {openPhysicalTrade} from './physical-operations-grid.mjs';
// A complete delivery month is reviewed and issued as a bill beside the daily determinations it gathers.
export async function run(actions){
 const {evaluate,wait,click,set,submit,check,shot,idle,fixture}=actions;
 await click('#nav-physical-operations');await openPhysicalTrade(actions,fixture.bills.tradeId);
 await wait("!document.querySelector('#physical-operations-tabs-cash').disabled&&"+idle);await click('#physical-operations-tabs-cash');
 const root='.gas-bills',field=name=>root+' [data-bills="'+name+'"]',node=name=>`document.querySelector(${JSON.stringify(field(name))})`;
 await wait(`${node('months')}?.querySelectorAll('tbody tr').length>0&&`+idle);
 await check('a complete month is offered for its bill and every payment is accounted for',
  `[...${node('months')}.querySelectorAll('tbody tr')].some(tr=>tr.cells[0].textContent==='2021-01'&&tr.cells[1].textContent==='Ready for its bill')&&['Payment','Fee'].every(name=>[...${node('coverage')}.querySelectorAll('tbody tr')].some(tr=>tr.cells[0].textContent===name&&tr.cells[3].textContent==='Covered'))`);
 await evaluate(`[...${node('months')}.querySelectorAll('tbody tr')].find(tr=>tr.cells[0].textContent==='2021-01').click()`);await wait(`${node('month')}.value==='2021-01-01'`);
 for(const [name,value] of [['scope','gas_trade_month_gross_v1'],['evidence','Synthetic browser bill review']])await set(field(name),value);
 await submit(root+' form');await wait(`!${node('confirm')}.hidden`);
 await check('the reviewed bill states the managed pay and receive totals separately',
  `(()=>{const box=${node('review')},facts=Object.fromEntries([...box.querySelectorAll('dl>div')].map(d=>[d.querySelector('dt').textContent,d.querySelector('dd').textContent]));
   return box.querySelector('h4').textContent==='Bill for 2021-01 · 4 lines'&&facts['Payments we pay']==='-600 usd'&&facts['Payments we receive']==='20 usd'&&
    box.querySelectorAll('tbody tr').length===4&&${node('confirm')}.textContent==='Issue reviewed bill';})()`);
 await click(field('confirm'));
 await wait(`document.querySelector('#physical-operations-pending').hidden&&${node('documents')}?.textContent.includes('Synthetic browser bill review')&&`+idle,60000);
 await check('the issued bill is listed with its lines and the month accepts no second bill',
  `['Bill','-600','20'].every(t=>${node('documents')}.textContent.includes(t))&&${node('lines')}.querySelectorAll('tbody tr').length===4&&[...${node('months')}.querySelectorAll('tbody tr')].some(tr=>tr.cells[0].textContent==='2021-01'&&tr.cells[1].textContent==='Issued')&&${node('month')}.value===''`);
 await check('monthly bills fit the viewport','document.documentElement.scrollWidth<=innerWidth');await shot('gas-monthly-bill');
}
