/*
 * AutoRefresh — shared matching utilities.
 *
 * This file is loaded both by the content script (before content.js) and by
 * the popup (via a <script> tag). It defines a global `AutoRefreshMatch`
 * object so both contexts can share the exact same matching/precedence logic.
 *
 * A "filter" looks like:
 *   {
 *     id:       string   // unique id
 *     pattern:  string   // exact URL, glob (with *), or regex source
 *     interval: number   // seconds between refreshes
 *     type:     "exact" | "wildcard" | "regex"
 *     enabled:  boolean
 *   }
 */
(function (global) {
  "use strict";

  // Escape a string so it can be embedded literally inside a RegExp.
  function escapeRegExp(str) {
    return str.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  }

  // Does a filter contain wildcard syntax? Used to auto-classify a pattern
  // when the user hasn't explicitly chosen a type.
  function looksLikeWildcard(pattern) {
    return pattern.indexOf("*") !== -1;
  }

  // Normalize/derive the effective type of a filter. Older stored filters or
  // ones created from the "enable on this page" button may not carry a type.
  function effectiveType(filter) {
    if (filter.type === "regex") return "regex";
    if (filter.type === "exact") return "exact";
    if (filter.type === "wildcard") return "wildcard";
    // Auto-detect when not specified.
    return looksLikeWildcard(filter.pattern) ? "wildcard" : "exact";
  }

  // Build a RegExp that tests whether a URL matches a filter.
  // Returns null if the pattern can't be compiled (e.g. bad regex).
  function compile(filter) {
    const type = effectiveType(filter);
    try {
      if (type === "regex") {
        return new RegExp(filter.pattern);
      }
      if (type === "wildcard") {
        // Treat the pattern as a glob: escape everything, then turn the
        // escaped "*" back into ".*". Anchored so the whole URL must match.
        const escaped = escapeRegExp(filter.pattern).replace(/\\\*/g, ".*");
        return new RegExp("^" + escaped + "$");
      }
      // Exact: anchored, fully escaped — matches one specific URL.
      return new RegExp("^" + escapeRegExp(filter.pattern) + "$");
    } catch (e) {
      return null;
    }
  }

  // Does this filter match the given URL?
  function matches(filter, url) {
    const re = compile(filter);
    return re ? re.test(url) : false;
  }

  // A "specificity" score so the most precise match wins among candidates.
  // Higher is better. Exact (single-URL) filters always beat wildcard/regex.
  // Within a category we prefer the longest literal pattern, which is a good
  // proxy for "more specific".
  function specificity(filter) {
    const type = effectiveType(filter);
    // Exact gets a huge base score so it always supersedes wildcard/regex.
    const base = type === "exact" ? 1000000 : 0;
    // Count non-wildcard characters as the literal-length proxy.
    const literalLength = filter.pattern.replace(/\*/g, "").length;
    return base + literalLength;
  }

  // Given all filters and a URL, return the single best matching ENABLED
  // filter, or null if none match. Exact URLs supersede wildcards; among
  // ties the most specific (longest literal) pattern wins.
  function findBestMatch(filters, url) {
    let best = null;
    let bestScore = -1;
    for (const filter of filters) {
      if (!filter || filter.enabled === false) continue;
      if (!matches(filter, url)) continue;
      const score = specificity(filter);
      if (score > bestScore) {
        bestScore = score;
        best = filter;
      }
    }
    return best;
  }

  global.AutoRefreshMatch = {
    escapeRegExp: escapeRegExp,
    looksLikeWildcard: looksLikeWildcard,
    effectiveType: effectiveType,
    compile: compile,
    matches: matches,
    specificity: specificity,
    findBestMatch: findBestMatch,
  };
})(typeof self !== "undefined" ? self : this);
