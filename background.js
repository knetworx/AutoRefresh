/*
 * AutoRefresh — background service worker.
 *
 * The heavy lifting happens in the content script and popup; this worker just
 * keeps the toolbar badge in sync so you can tell at a glance whether the page
 * in the active tab is being auto-refreshed.
 */
importScripts("match.js", "storage.js");

const ON_COLOR = "#2e7d32";

async function updateBadgeForTab(tab) {
  if (!tab || !tab.id || !tab.url) return;
  // Only http(s) pages are eligible.
  if (!/^https?:/i.test(tab.url)) {
    chrome.action.setBadgeText({ tabId: tab.id, text: "" });
    return;
  }
  const filters = await AutoRefreshStorage.get();
  const match = AutoRefreshMatch.findBestMatch(filters, tab.url);
  if (match) {
    chrome.action.setBadgeBackgroundColor({ tabId: tab.id, color: ON_COLOR });
    chrome.action.setBadgeText({ tabId: tab.id, text: "ON" });
  } else {
    chrome.action.setBadgeText({ tabId: tab.id, text: "" });
  }
}

function refreshActiveTabBadge() {
  chrome.tabs.query({ active: true, lastFocusedWindow: true }, (tabs) => {
    if (tabs && tabs[0]) updateBadgeForTab(tabs[0]);
  });
}

chrome.tabs.onUpdated.addListener((tabId, info, tab) => {
  if (info.status === "complete" || info.url) updateBadgeForTab(tab);
});

chrome.tabs.onActivated.addListener(({ tabId }) => {
  chrome.tabs.get(tabId, (tab) => {
    if (!chrome.runtime.lastError) updateBadgeForTab(tab);
  });
});

chrome.storage.onChanged.addListener((changes, area) => {
  if (area === "sync" && changes[AutoRefreshStorage.KEY]) {
    refreshActiveTabBadge();
  }
});

chrome.runtime.onInstalled.addListener(refreshActiveTabBadge);
chrome.runtime.onStartup.addListener(refreshActiveTabBadge);
