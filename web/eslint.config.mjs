import js from "@eslint/js";
import globals from "globals";
import tseslint from "typescript-eslint";

// These modules are read as text and evaluated in the test browser's page, not in Node.
const pageModules = [
  "tests/scheduled-running-ticket.fixture.mjs",
  "tests/side-calendar.fixture.mjs",
  "tests/side-card-layout.fixture.mjs",
];
// `const {omitted, ...rest} = value` is how the code builds a record without one field.
// A leading underscore names a parameter that a signature requires and its body does not read.
const unusedVariables = [
  "error",
  { ignoreRestSiblings: true, argsIgnorePattern: "^_" },
];

export default [
  { ignores: ["dist/"] },
  js.configs.recommended,
  {
    linterOptions: { reportUnusedDisableDirectives: "error" },
    languageOptions: { ecmaVersion: 2024, sourceType: "module" },
    rules: {
      "no-unused-vars": unusedVariables,
      // A binding its closures read before the one statement that assigns it is declared ahead on purpose.
      "prefer-const": ["error", { ignoreReadBeforeAssign: true }],
    },
  },
  {
    files: ["**/*.mjs"],
    ignores: pageModules,
    languageOptions: { globals: globals.node },
  },
  { files: pageModules, languageOptions: { globals: globals.browser } },
  // The parser reads TypeScript through the 6.0 API aliased as `typescript`; `tsc` (7.0, `@typescript/native`) still typechecks and emits.
  ...tseslint.configs.recommended.map((config) => ({
    ...config,
    files: ["src/**/*.ts"],
  })),
  {
    files: ["src/**/*.ts"],
    rules: { "@typescript-eslint/no-unused-vars": unusedVariables },
  },
  // The table and chart libraries are declared by hand only as far as the code calls them; their cells, rows and events stay untyped.
  {
    files: ["src/vendor/*.d.ts", "src/data-grid.ts"],
    rules: { "@typescript-eslint/no-explicit-any": "off" },
  },
];
