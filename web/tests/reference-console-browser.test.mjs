import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import {
  withBrowserPage,
  browserAvailable,
  browserTestTimeout,
} from "./browser-page.mjs";

const markup = readFileSync(
  new URL("../src/index.html", import.meta.url),
  "utf8",
);
const shell = markup.match(/<nav id="reference-console"[^>]*>.*?<\/nav>/s)[0];
// The sidebar's Reference Data entries, one for each area of the menu.
const areas =
  '<div id="areas">' +
  ["curves", "time", "products", "pricing"]
    .map((id) => `<button data-area="${id}"></button>`)
    .join("") +
  "</div>";
const html = `<link rel="stylesheet" href="/app.css">${areas}${shell}`;
const setup = `(async()=>{window.opened=[];window.searched=[];window.blocked=false;
 window.menu=[{id:'curves',name:'Curves',entries:[{id:'custom-curves',name:'Curve builder',page:'custom-curves'}]},
  {id:'time',name:'Calendars',entries:[{id:'calendars',name:'Calendars',page:'reference',table:'calendars'},{id:'power',name:'Power TOUs',page:'power'}]}];
 window.console_=(await import('/reference-console.js')).setupReferenceConsole({host:document.querySelector('#reference-console'),menu:()=>menu,open:entry=>opened.push(entry.id),search:text=>searched.push(text),areas:document.querySelector('#areas'),busy:()=>blocked,pendingContext:()=>!!window.pendingContext});
 console_.show('power');})()`;
// The entries the page lists: those of the area shown.
const listed = `[...document.querySelectorAll('#reference-console ul:not([hidden]) li')].map(n=>n.textContent)`;
const current = `document.querySelector('#reference-console [aria-current=page]')?.textContent`;
const browser = { skip: !browserAvailable, timeout: browserTestTimeout };

test(
  "an entry asks to open and is not marked until the page has moved",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate("document.querySelector('#nav-custom-curves').click()");
      assert.deepEqual(
        await evaluate("opened"),
        ["custom-curves"],
        "one request to the existing page controller",
      );
      assert.equal(
        await evaluate(current),
        "Power TOUs",
        "a refused leave keeps the shown entry marked",
      );
      await evaluate("console_.show('custom-curves')");
      assert.equal(await evaluate(current), "Curve builder");
    });
  },
);
test("the shown page is not opened again", browser, async () => {
  await withBrowserPage(html, async (evaluate) => {
    await evaluate(setup);
    await evaluate("document.querySelector('#nav-power').click()");
    assert.deepEqual(await evaluate("opened"), []);
  });
});
test(
  "a pending context change lets the shown page be opened again, so the existing guard can apply it",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        "window.pendingContext=true;document.querySelector('#nav-power').click()",
      );
      assert.deepEqual(await evaluate("opened"), ["power"]);
    });
  },
);
test(
  "the page lists the entries of the area shown, and no other area",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      assert.deepEqual(await evaluate(listed), ["Calendars", "Power TOUs"]);
      assert.equal(
        await evaluate(
          "document.querySelectorAll('#reference-console :is(details,summary)').length",
        ),
        0,
        "nothing to unfold",
      );
      await evaluate(
        "menu=[{id:'curves',name:'Curves',entries:[{id:'curve-definitions',name:'Curve definitions',page:'curve-definitions'},menu[0].entries[0]]},menu[1]];console_.show('custom-curves')",
      );
      assert.deepEqual(await evaluate(listed), [
        "Curve definitions",
        "Curve builder",
      ]);
    });
  },
);
test(
  "an area of one entry lists nothing to choose between, and the search stays",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate("console_.show('custom-curves')");
      assert.deepEqual(await evaluate(listed), []);
      assert.equal(
        await evaluate(
          "document.querySelector('#reference-console').hidden||document.querySelector('#reference-search-all').hidden",
        ),
        false,
      );
    });
  },
);
test(
  "submitting the search box searches reference data and leaves the entries listed",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        "{const t=document.querySelector('#reference-search-all-text');t.value='tou';t.dispatchEvent(new Event('input',{bubbles:true}));document.querySelector('#reference-search-all').requestSubmit();}",
      );
      assert.deepEqual(await evaluate("searched"), ["tou"]);
      assert.deepEqual(await evaluate(listed), ["Calendars", "Power TOUs"]);
    });
  },
);
const views = `menu=[{id:'pricing',name:'Pricing',entries:[{id:'configuration',name:'Contract pricing',page:'configuration',view:'contracts'},{id:'publications',name:'Publications',page:'configuration',view:'publications',alsoTables:['price_index_definitions']},{id:'sources',name:'Data sources',page:'reference',table:'sources'}]}];`;
test(
  "an entry that is one view of a page is marked by that view, and another view of the page opens",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        views + "console_.show('configuration',undefined,'contracts')",
      );
      assert.equal(await evaluate(current), "Contract pricing");
      await evaluate(
        "document.querySelector('#nav-configuration').click();document.querySelector('#nav-publications').click()",
      );
      assert.deepEqual(
        await evaluate("opened"),
        ["publications"],
        "the view shown is not opened again",
      );
      await evaluate("console_.show('configuration',undefined,'publications')");
      assert.equal(await evaluate(current), "Publications");
      assert.equal(
        await evaluate(
          "document.querySelector('#areas [data-area=pricing]').classList.contains('active')",
        ),
        true,
      );
    });
  },
);
test(
  "a table read from another entry marks that entry, which opens its own page when chosen",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        views + "console_.show('reference','price_index_definitions')",
      );
      assert.equal(await evaluate(current), "Publications");
      await evaluate("document.querySelector('#nav-publications').click()");
      assert.deepEqual(await evaluate("opened"), ["publications"]);
    });
  },
);
const area = (id) => `document.querySelector('#areas [data-area=${id}]')`;
test(
  "the sidebar lists the areas this menu has and marks the one shown",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      assert.deepEqual(
        await evaluate(
          `['curves','time','products','pricing'].map(id=>document.querySelector('#areas [data-area='+id+']').hidden)`,
        ),
        [false, false, true, true],
      );
      assert.deepEqual(
        await evaluate(
          `['curves','time'].map(id=>document.querySelector('#areas [data-area='+id+']').classList.contains('active'))`,
        ),
        [false, true],
      );
      await evaluate("console_.reset()");
      assert.equal(
        await evaluate(`${area("time")}.classList.contains('active')`),
        false,
        "no area is marked outside the console",
      );
    });
  },
);
test(
  "an area opens the entry last shown in it, else its first, and the area shown is not opened again",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(`${area("time")}.click()`);
      assert.deepEqual(
        await evaluate("opened"),
        [],
        "Power TOUs is shown, in Calendars",
      );
      await evaluate(`${area("curves")}.click()`);
      assert.deepEqual(await evaluate("opened"), ["custom-curves"]);
      await evaluate(`console_.show('custom-curves');${area("time")}.click()`);
      assert.deepEqual(
        await evaluate("opened"),
        ["custom-curves", "power"],
        "the entry last shown in Calendars",
      );
      await evaluate(
        `console_.reset();console_.show('custom-curves');${area("time")}.click()`,
      );
      assert.deepEqual(
        await evaluate("opened"),
        ["custom-curves", "power", "calendars"],
        "the first entry of Calendars",
      );
      await evaluate(`blocked=true;${area("time")}.click()`);
      assert.equal(
        (await evaluate("opened")).length,
        3,
        "nothing opens while the application is busy",
      );
    });
  },
);
test(
  "entries are disabled while the application is busy",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate("blocked=true;console_.sync()");
      assert.equal(
        await evaluate("document.querySelector('#nav-custom-curves').disabled"),
        true,
      );
    });
  },
);
test(
  "the console shows for its pages and hides elsewhere",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      assert.equal(
        await evaluate("document.querySelector('#reference-console').hidden"),
        false,
      );
      await evaluate("console_.show('market')");
      assert.equal(
        await evaluate("document.querySelector('#reference-console').hidden"),
        true,
      );
      await evaluate("console_.show('reference')");
      assert.equal(
        await evaluate("document.querySelector('#reference-console').hidden"),
        false,
        "reference shows the console before its table is known",
      );
    });
  },
);
test(
  "before the tables are read every area is listed, and one of tables opens once they are",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate("menu=[menu[0]];console_.reset()");
      assert.equal(await evaluate(`${area("products")}.hidden`), false);
      await evaluate(`${area("products")}.click()`);
      assert.deepEqual(
        await evaluate("opened"),
        ["reference"],
        "the console opens, where its tables are read",
      );
      await evaluate(
        "console_.show('reference');menu=[menu[0],{id:'products',name:'Products',entries:[{id:'products',name:'Products',page:'reference',table:'products'}]}];blocked=true;console_.sync()",
      );
      assert.deepEqual(
        await evaluate("opened"),
        ["reference"],
        "it waits for the application to be free",
      );
      await evaluate("blocked=false;console_.sync();console_.sync()");
      assert.deepEqual(await evaluate("opened"), ["reference", "products"]);
    });
  },
);
test(
  "an area asked for and then left is not opened later",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        `menu=[menu[0]];console_.reset();${area("products")}.click();console_.show('custom-curves')`,
      );
      await evaluate(
        "menu=[menu[0],{id:'products',name:'Products',entries:[{id:'products',name:'Products',page:'reference',table:'products'}]}];console_.show('reference')",
      );
      assert.deepEqual(await evaluate("opened"), ["reference"]);
    });
  },
);
test(
  "a refused move leaves focus where it is, even after the application is free again",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        "const outside=document.createElement('button');outside.id='outside';document.body.append(outside);document.querySelector('#nav-custom-curves').click();blocked=true;console_.sync();outside.focus();blocked=false;console_.sync()",
      );
      assert.equal(await evaluate("document.activeElement.id"), "outside");
      await evaluate(
        "blocked=true;console_.sync();blocked=false;console_.show('custom-curves')",
      );
      assert.equal(
        await evaluate("document.activeElement.id"),
        "outside",
        "a later move does not reclaim focus for a refused one",
      );
    });
  },
);
test(
  "the shown entry takes focus back once its page has opened",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(setup);
      await evaluate(
        "document.querySelector('#nav-table-calendars').click();blocked=true;console_.sync();blocked=false;console_.show('reference','calendars')",
      );
      assert.equal(
        await evaluate("document.activeElement.id"),
        "nav-table-calendars",
      );
    });
  },
);
test(
  "an entry with several pages reopens the one last shown",
  browser,
  async () => {
    await withBrowserPage(html, async (evaluate) => {
      await evaluate(`(async()=>{window.pages=[];window.menu=[{id:'physical',name:'Locations & delivery',entries:[{id:'delivery-setup',name:'Delivery setup',page:'gas-setup',alsoPages:['crude-setup']}]}];
   window.console_=(await import('/reference-console.js')).setupReferenceConsole({host:document.querySelector('#reference-console'),menu:()=>menu,open:entry=>pages.push(entry.page),search:()=>{},busy:()=>false});
   console_.show('crude-setup');console_.show('market');})()`);
      await evaluate("document.querySelector('#nav-delivery-setup').click()");
      assert.deepEqual(await evaluate("pages"), ["crude-setup"]);
    });
  },
);
