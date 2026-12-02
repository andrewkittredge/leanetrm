import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

const html = await readFile(
  new URL("../src/index.html", import.meta.url),
  "utf8",
);
const page = html
  .match(/<section id="interval-series-page"[\s\S]*?<\/section>/)[0]
  .replace(" hidden", "");
test(
  "interval authoring shows specification and clock names while saving their exact codes",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(page, async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupIntervalSeries}=await import('/interval-series-view.js');
  const catalog={knownAt:'2027-01-01T00:00:00Z',series:[],canDefine:true,canRevise:true,choices:{resolutions:[60],clocks:['eastern_clock'],clockLabels:[{code:'eastern_clock',label:'America/New_York'}],specifications:{capacity_factor_forecast:['capacity_fraction']},specificationLabels:[{kind:'capacity_factor_forecast',code:'capacity_fraction',label:'Factor · 0 to 1',unit:'Unitless'}]}};
  let sent,work;const api=async(path,body)=>{
   if(path==='interval-series')return catalog;
   if(path==='interval-series/define'){sent=body;catalog.series=[{...body,id:'saved-series',head:0,specificationLabel:'Factor · 0 to 1',unit:'Unitless',clockLabel:'America/New_York'}];return {requestId:body.requestId,seriesId:'saved-series',revision:0,intervals:0};}
   if(path==='interval-series/latest')return {window:null};
   throw Error('Unexpected '+path);
  };
  const view=setupIntervalSeries({api,act:fn=>work=fn(),busy:()=>false,zone:()=>'UTC',identity:()=>'synthetic-user'});await view.load();
  const field=id=>document.getElementById('interval-series-'+id);
  field('kind').value='capacity_factor_forecast';field('kind').dispatchEvent(new Event('change'));
  const label=field('specification').options[1].textContent,clock=field('clock').options[1].textContent;
  field('code').value='synthetic_capacity';field('name').value='Capacity forecast';field('specification').value='capacity_fraction';field('clock').value='eastern_clock';field('minutes').value='60';
  field('define-form').dispatchEvent(new Event('submit',{cancelable:true}));await work;
  const summary=field('summary').textContent,receipt=field('defined').textContent;
  catalog.series[0].specificationLabel='Synthetic energy · E_A';catalog.series[0].specificationBasis='standard_energy';await view.load();
  const quoteSummary=field('summary').textContent;
  return {label,clock,quoteSummary,sent:{code:sent.code,name:sent.name,specification:sent.specification,clock:sent.clock,kind:sent.kind},summary,receipt};
 })()`);
      assert.equal(result.label, "Factor · 0 to 1");
      assert.equal(result.clock, "America/New York");
      assert.deepEqual(result.sent, {
        code: "synthetic_capacity",
        name: "Capacity forecast",
        specification: "capacity_fraction",
        clock: "eastern_clock",
        kind: "capacity_factor_forecast",
      });
      assert.match(result.summary, /Factor · 0 to 1 · America\/New York/);
      assert.doesNotMatch(result.summary, /capacity_fraction|eastern_clock/);
      assert.match(
        result.quoteSummary,
        /Synthetic energy · E_A · Standard Energy/,
      );
      assert.doesNotMatch(result.quoteSummary, /standard_energy/);
      assert.equal(
        result.receipt,
        "Defined Capacity forecast. Import values to give it its first revision.",
      );
    }),
);
