import test from "node:test";
import assert from "node:assert/strict";
import {
  withBrowserPage,
  browserAvailable,
  browserTestTimeout,
} from "./browser-page.mjs";
import {
  journeyProbeSource,
  navigateDiagnosticScreen,
} from "../../tools/hosted-journey-probe.mjs";

test(
  "hosted timing waits for every expected grid key and rendered frames",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    const vendor =
      "data:text/javascript," +
      encodeURIComponent(
        "export const TabulatorFull={findTable:()=>[{getData:()=>window.fixtureRows}]};",
      );
    const page = `<script type="importmap">${JSON.stringify({ imports: { "/vendor/tabulator.js": vendor } })}</script><section id="futures-page" data-pricing-state="pending" data-pricing-context="synthetic"><div id="blotter-facts-preview"><table><tbody></tbody></table></div><div id="desk-positions"><div class="standard-data-grid"><div class="tabulator-row">Rendered synthetic row</div></div></div></section>`;
    await withBrowserPage(page, async (evaluate) => {
      await evaluate(journeyProbeSource);
      await evaluate(
        `window.fixtureRows=[{__key:'b'}];window.__hostedJourney.blotterClicked=performance.timeOrigin+performance.now();window.__hostedJourney.expectedKeys=['a','b'];document.querySelector('tbody').innerHTML='<tr><td>Booked fact</td></tr>';document.getElementById('futures-page').dataset.pricingState='complete';true`,
      );
      await evaluate(
        "new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))",
      );
      assert.equal(
        await evaluate("window.__hostedJourney.gridPainted"),
        undefined,
        "the page flag alone does not prove the complete grid",
      );
      await evaluate("window.fixtureRows=[{__key:'b'},{__key:'a'}];true");
      for (
        let i = 0;
        i < 20 &&
        !(await evaluate("window.__hostedJourney.gridPainted!==undefined"));
        i++
      )
        await evaluate("new Promise(resolve=>requestAnimationFrame(resolve))");
      const measured = await evaluate("window.__hostedJourney");
      assert.equal(measured.installedRows, 2);
      assert.ok(measured.firstFacts >= measured.blotterClicked);
      assert.ok(measured.gridPainted > measured.firstFacts);
      assert.equal(measured.failure, undefined);
    });
  },
);

test(
  "automated form navigation leaves only its own diagnostic draft",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    const page = `<button id="next">Next product</button><section id="confirmation"></section><script>
 window.navigations=0;
 document.querySelector('#next').onclick=()=>setTimeout(()=>{const button=document.createElement('button');button.textContent='Discard changes';button.onclick=()=>{window.navigations++;button.remove();};document.querySelector('#confirmation').append(button);},0);
 </script>`;
    await withBrowserPage(page, async (evaluate) => {
      await assert.rejects(
        evaluate(`(${navigateDiagnosticScreen.toString()})('#next',false)`),
      );
      assert.equal(await evaluate("window.navigations"), 0);
      await evaluate(
        "document.querySelector('#confirmation').replaceChildren();true",
      );
      await evaluate(`(${navigateDiagnosticScreen.toString()})('#next',true)`);
      assert.equal(await evaluate("window.navigations"), 1);
    });
  },
);

test(
  "a grid replaced during painting is not reported as complete",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    const vendor =
      "data:text/javascript," +
      encodeURIComponent(
        "export const TabulatorFull={findTable:()=>[{getData:()=>window.fixtureRows}]};",
      );
    const page = `<script type="importmap">${JSON.stringify({ imports: { "/vendor/tabulator.js": vendor } })}</script><section id="futures-page" data-pricing-state="pending" data-pricing-context="synthetic"><div id="blotter-facts-preview"><table><tbody><tr><td>Fact</td></tr></tbody></table></div><div id="desk-positions"><div class="standard-data-grid"><div class="tabulator-row">Rendered row</div></div></div></section>`;
    await withBrowserPage(page, async (evaluate) => {
      await evaluate(journeyProbeSource);
      await evaluate(
        `window.fixtureRows=[{__key:'a'},{__key:'b'}];window.__hostedJourney.blotterClicked=performance.timeOrigin+performance.now();window.__hostedJourney.expectedKeys=['a','b'];const original=requestAnimationFrame;let frames=0;window.requestAnimationFrame=callback=>original(t=>{if(++frames===1)window.fixtureRows=[{__key:'other'}];callback(t);});document.getElementById('futures-page').dataset.pricingState='complete';true`,
      );
      await evaluate("new Promise(resolve=>setTimeout(resolve,120))");
      assert.equal(
        await evaluate("window.__hostedJourney.gridPainted"),
        undefined,
      );
    });
  },
);
