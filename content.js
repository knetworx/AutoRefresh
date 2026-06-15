/*
 * AutoRefresh — content script.
 *
 * Runs on every page. It looks up the stored filters, finds the best match for
 * the current URL (exact URLs beating wildcards), and if one is enabled it
 * schedules a reload. Because reloading destroys and re-creates this script,
 * the timer naturally repeats on each load — no persistent timer needed.
 *
 * It also watches storage so that toggling a filter off (or changing its
 * interval) from the popup takes effect without needing a manual reload.
 */
(function () {
  "use strict";

  const KEY = "filters";
  let timerId = null;
  let activeFilterId = null;

  function clearTimer() {
    if (timerId !== null) {
      clearTimeout(timerId);
      timerId = null;
    }
  }

  function schedule(filter) {
    clearTimer();
    activeFilterId = filter ? filter.id : null;
    if (!filter) return;

    const seconds = Number(filter.interval);
    if (!Number.isFinite(seconds) || seconds <= 0) return;

    timerId = setTimeout(() => {
      // Reload, bypassing cache is unnecessary; a normal reload re-runs the
      // page's own refresh logic and re-triggers this content script.
      location.reload();
    }, seconds * 1000);
  }

  function evaluate(filters) {
    const best = self.AutoRefreshMatch.findBestMatch(filters || [], location.href);
    schedule(best);
  }

  function load() {
    chrome.storage.sync.get({ [KEY]: [] }, (res) => {
      evaluate(Array.isArray(res[KEY]) ? res[KEY] : []);
    });
  }

  // React to changes made from the popup (enable/disable, interval edits, etc).
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area === "sync" && changes[KEY]) {
      evaluate(changes[KEY].newValue || []);
    }
  });

  load();
})();
