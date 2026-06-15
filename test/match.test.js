/*
 * Minimal test harness for the matching/precedence logic. Run with: node test/match.test.js
 * (No dependencies — loads match.js into a fake global and asserts behavior.)
 */
const fs = require("fs");
const path = require("path");
const vm = require("vm");

const src = fs.readFileSync(path.join(__dirname, "..", "match.js"), "utf8");
const sandbox = { self: {} };
vm.runInNewContext(src, sandbox);
const M = sandbox.self.AutoRefreshMatch;

let failures = 0;
function assert(cond, msg) {
  if (cond) {
    console.log("  ok  - " + msg);
  } else {
    failures++;
    console.error("FAIL  - " + msg);
  }
}

const f = (pattern, type, interval, enabled = true) => ({
  id: pattern + ":" + type,
  pattern,
  type,
  interval,
  enabled,
});

// --- basic matching ---
assert(
  M.matches(f("https://jira.mysite.com/issues/?filter=123", "exact", 30), "https://jira.mysite.com/issues/?filter=123"),
  "exact filter matches its exact URL"
);
assert(
  !M.matches(f("https://jira.mysite.com/issues/?filter=123", "exact", 30), "https://jira.mysite.com/issues/?filter=999"),
  "exact filter does not match a different URL"
);
assert(
  M.matches(f("https://jira.mysite.com/*", "wildcard", 30), "https://jira.mysite.com/issues/?filter=123"),
  "wildcard filter matches a deep URL"
);
assert(
  !M.matches(f("https://jira.mysite.com/*", "wildcard", 30), "https://other.com/x"),
  "wildcard filter does not match a different host"
);
assert(
  M.matches(f("^https://jira\\..*/browse/", "regex", 30), "https://jira.mysite.com/browse/ABC-1"),
  "regex filter matches"
);

// --- precedence: exact beats wildcard (the headline requirement) ---
const filters = [
  f("https://jira.mysite.com/*", "wildcard", 30),
  f("https://jira.mysite.com/issues/?filter=123", "exact", 15),
];
const best = M.findBestMatch(filters, "https://jira.mysite.com/issues/?filter=123");
assert(best && best.interval === 15, "exact (15s) supersedes wildcard (30s) on the exact URL");

const wildOnly = M.findBestMatch(filters, "https://jira.mysite.com/dashboards");
assert(wildOnly && wildOnly.interval === 30, "wildcard (30s) applies to other pages on the site");

// --- precedence among wildcards: most specific (longest literal) wins ---
const wilds = [
  f("https://jira.mysite.com/*", "wildcard", 60),
  f("https://jira.mysite.com/projects/*", "wildcard", 20),
];
const deeper = M.findBestMatch(wilds, "https://jira.mysite.com/projects/FOO");
assert(deeper && deeper.interval === 20, "more specific wildcard wins over broader wildcard");

// --- disabled filters are ignored ---
const disabled = [f("https://jira.mysite.com/*", "wildcard", 30, false)];
assert(M.findBestMatch(disabled, "https://jira.mysite.com/x") === null, "disabled filters never match");

// --- no match returns null ---
assert(M.findBestMatch(filters, "https://example.com/") === null, "no match -> null");

// --- invalid regex does not throw, just doesn't match ---
assert(!M.matches(f("(", "regex", 30), "https://x.com/"), "invalid regex is treated as non-matching");

// --- auto-detected type: pattern with * is wildcard, otherwise exact ---
assert(M.effectiveType({ pattern: "https://a.com/*" }) === "wildcard", "auto type: * -> wildcard");
assert(M.effectiveType({ pattern: "https://a.com/page" }) === "exact", "auto type: no * -> exact");

console.log("\n" + (failures ? failures + " FAILURE(S)" : "All tests passed."));
process.exit(failures ? 1 : 0);
