import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  withBrowserPage,
  browserTestTimeout,
} from "./browser-page.mjs";
import { indexedCashFixture } from "./indexed-crude.fixture.mjs";
const browser = { skip: !browserAvailable, timeout: browserTestTimeout };

test(
  "shared indexed evidence preserves exact quantities, independent cash and contractual dates across display zones",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main id="host"></main>',
      async (evaluate, command) => {
        await evaluate(
          `(async()=>{window.detail=${JSON.stringify(indexedCashFixture())};window.render=(await import('/crude-indexed-summary.js')).renderIndexedCrudeSummary;render(document.querySelector('#host'),detail,'UTC');})()`,
        );
        const text = await evaluate(
          "document.querySelector('#host').textContent",
        );
        for (const value of [
          "catalog volume unit",
          "400.000000000000000001",
          "599.999999999999999999",
          "900719925474099312345 / 30000000000000000001",
          "CAD",
          "-30000.01",
          "-10000.01",
          "-20000",
          "Supplier adjustment",
          "exact-observation",
          "Apr 5, 2032",
          "Separate fixed handling fee",
        ])
          assert.ok(text.includes(value), value);
        await evaluate(
          "document.querySelector('[data-indexed-section=pricing]').open=true;render(document.querySelector('#host'),detail,'America/Chicago')",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-indexed-section=pricing]').open",
          ),
          true,
        );
        assert.match(
          await evaluate("document.querySelector('#host').textContent"),
          /Apr 5, 2032/,
        );
        await command("Emulation.setDeviceMetricsOverride", {
          width: 480,
          height: 850,
          deviceScaleFactor: 1,
          mobile: false,
        });
        await evaluate(
          "for(const details of document.querySelectorAll('details'))details.open=true",
        );
        assert.equal(
          await evaluate("document.documentElement.scrollWidth<=innerWidth"),
          true,
        );
      },
    ),
);
