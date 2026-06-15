/*
 * AutoRefresh — popup UI controller.
 */
(function () {
  "use strict";

  const M = self.AutoRefreshMatch;
  const Store = self.AutoRefreshStorage;

  // DOM refs
  const urlEl = document.getElementById("current-url");
  const statusEl = document.getElementById("current-status");
  const statusText = document.getElementById("status-text");
  const intervalInput = document.getElementById("current-interval");
  const enableBtn = document.getElementById("enable-btn");
  const hintEl = document.getElementById("current-hint");
  const listEl = document.getElementById("filter-list");
  const emptyMsg = document.getElementById("empty-msg");
  const addBtn = document.getElementById("add-filter-btn");
  const rowTemplate = document.getElementById("filter-row-template");

  let currentUrl = "";
  let filters = [];

  function getActiveTab() {
    return new Promise((resolve) => {
      chrome.tabs.query({ active: true, currentWindow: true }, (tabs) => {
        resolve(tabs && tabs[0] ? tabs[0] : null);
      });
    });
  }

  // The exact (single-URL) filter for the current page, if one exists.
  function findCurrentExact() {
    return filters.find(
      (f) => M.effectiveType(f) === "exact" && f.pattern === currentUrl
    );
  }

  function renderCurrent() {
    urlEl.textContent = currentUrl || "(no page)";
    urlEl.title = currentUrl;

    const best = M.findBestMatch(filters, currentUrl);
    const exact = findCurrentExact();

    // Status line reflects whatever filter is actually driving refreshes here.
    if (best) {
      statusEl.classList.add("on");
      const typeLabel = M.effectiveType(best);
      statusText.textContent =
        "Refreshing every " +
        best.interval +
        "s (" +
        (typeLabel === "exact" ? "this URL" : typeLabel + ": " + best.pattern) +
        ")";
    } else {
      statusEl.classList.remove("on");
      statusText.textContent = "Not refreshing this page";
    }

    // Pre-fill the interval input with the most relevant value.
    if (exact) intervalInput.value = exact.interval;
    else if (best) intervalInput.value = best.interval;

    // Configure the enable/disable button.
    const httpOk = /^https?:/i.test(currentUrl);
    enableBtn.disabled = !httpOk;
    if (exact && exact.enabled !== false) {
      enableBtn.textContent = "Disable for this page";
      enableBtn.classList.add("danger");
    } else {
      enableBtn.textContent = "Enable for this page";
      enableBtn.classList.remove("danger");
    }

    if (!httpOk) {
      hintEl.textContent = "AutoRefresh only works on http(s) pages.";
    } else if (best && (!exact || exact.enabled === false)) {
      hintEl.textContent =
        "This page is matched by a saved " +
        M.effectiveType(best) +
        " filter.";
    } else {
      hintEl.textContent = "";
    }
  }

  async function onEnableClick() {
    const exact = findCurrentExact();
    const seconds = Math.max(1, parseInt(intervalInput.value, 10) || 30);

    if (exact && exact.enabled !== false) {
      // Currently enabled via an exact filter for this URL → disable but keep
      // it stored so it's remembered for next time.
      filters = await Store.update(exact.id, { enabled: false });
    } else if (exact) {
      // Re-enable existing, applying the chosen interval.
      filters = await Store.update(exact.id, { enabled: true, interval: seconds });
    } else {
      // Create a new exact filter for this URL.
      filters = await Store.upsert({
        pattern: currentUrl,
        interval: seconds,
        type: "exact",
        enabled: true,
      });
    }
    render();
  }

  function makeRow(filter) {
    const node = rowTemplate.content.firstElementChild.cloneNode(true);
    const enabled = node.querySelector(".filter-enabled");
    const pattern = node.querySelector(".filter-pattern");
    const type = node.querySelector(".filter-type");
    const interval = node.querySelector(".filter-interval");
    const del = node.querySelector(".delete-btn");
    const activeBadge = node.querySelector(".active-badge");
    const invalidBadge = node.querySelector(".invalid-badge");

    enabled.checked = filter.enabled !== false;
    pattern.value = filter.pattern;
    type.value = M.effectiveType(filter);
    interval.value = filter.interval;

    // Mark the row that is currently driving refreshes on this page.
    const best = M.findBestMatch(filters, currentUrl);
    activeBadge.hidden = !(best && best.id === filter.id);

    function validate() {
      const ok = M.compile({ pattern: pattern.value, type: type.value }) !== null;
      invalidBadge.hidden = ok;
      return ok;
    }
    validate();

    async function persist() {
      const seconds = Math.max(1, parseInt(interval.value, 10) || 1);
      interval.value = seconds;
      filters = await Store.update(filter.id, {
        pattern: pattern.value.trim(),
        type: type.value,
        interval: seconds,
        enabled: enabled.checked,
      });
      render();
    }

    enabled.addEventListener("change", persist);
    type.addEventListener("change", persist);
    interval.addEventListener("change", persist);
    pattern.addEventListener("input", validate);
    pattern.addEventListener("change", () => {
      if (pattern.value.trim()) persist();
    });
    del.addEventListener("click", async () => {
      filters = await Store.remove(filter.id);
      render();
    });

    return node;
  }

  function renderList() {
    listEl.innerHTML = "";
    if (!filters.length) {
      emptyMsg.hidden = false;
      return;
    }
    emptyMsg.hidden = true;

    // Show exact filters first, then wildcard/regex, longest-literal first —
    // i.e. roughly the order in which they take precedence.
    const sorted = filters
      .slice()
      .sort((a, b) => M.specificity(b) - M.specificity(a));

    for (const f of sorted) listEl.appendChild(makeRow(f));
  }

  function render() {
    renderCurrent();
    renderList();
  }

  async function onAddClick() {
    filters = await Store.upsert({
      pattern: currentUrl && /^https?:/i.test(currentUrl) ? currentUrl : "",
      interval: 30,
      type: currentUrl ? "exact" : "wildcard",
      enabled: true,
    });
    render();
    // Focus the pattern field of the newly added (top) row for quick editing.
    const firstPattern = listEl.querySelector(".filter-pattern");
    if (firstPattern && !firstPattern.value) firstPattern.focus();
  }

  async function init() {
    const tab = await getActiveTab();
    currentUrl = tab && tab.url ? tab.url : "";
    filters = await Store.get();
    render();
  }

  enableBtn.addEventListener("click", onEnableClick);
  addBtn.addEventListener("click", onAddClick);

  // Keep the popup live if storage changes elsewhere.
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area === "sync" && changes[Store.KEY]) {
      filters = changes[Store.KEY].newValue || [];
      render();
    }
  });

  init();
})();
