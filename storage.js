/*
 * AutoRefresh — storage helpers.
 *
 * Filters are persisted in chrome.storage.sync under the key "filters" so they
 * follow the user across signed-in Chrome instances. This file exposes a small
 * promise-based API and is loaded by both the background worker and the popup.
 */
(function (global) {
  "use strict";

  const KEY = "filters";

  function get() {
    return new Promise((resolve) => {
      chrome.storage.sync.get({ [KEY]: [] }, (res) => {
        resolve(Array.isArray(res[KEY]) ? res[KEY] : []);
      });
    });
  }

  function set(filters) {
    return new Promise((resolve) => {
      chrome.storage.sync.set({ [KEY]: filters }, () => resolve(filters));
    });
  }

  function makeId() {
    return "f_" + Date.now().toString(36) + "_" + Math.random().toString(36).slice(2, 8);
  }

  // Add a new filter or, if one with the same pattern already exists, update
  // its interval/type/enabled in place. Returns the saved filter list.
  async function upsert(filter) {
    const filters = await get();
    const idx = filters.findIndex(
      (f) => f.pattern === filter.pattern && (f.type || "exact") === (filter.type || "exact")
    );
    if (idx >= 0) {
      filters[idx] = Object.assign({}, filters[idx], filter, { id: filters[idx].id });
    } else {
      filters.push(Object.assign({ id: makeId(), enabled: true }, filter));
    }
    await set(filters);
    return filters;
  }

  async function update(id, changes) {
    const filters = await get();
    const idx = filters.findIndex((f) => f.id === id);
    if (idx >= 0) {
      filters[idx] = Object.assign({}, filters[idx], changes, { id: id });
      await set(filters);
    }
    return filters;
  }

  async function remove(id) {
    const filters = (await get()).filter((f) => f.id !== id);
    await set(filters);
    return filters;
  }

  global.AutoRefreshStorage = {
    KEY: KEY,
    get: get,
    set: set,
    upsert: upsert,
    update: update,
    remove: remove,
    makeId: makeId,
  };
})(typeof self !== "undefined" ? self : this);
