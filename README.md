# AutoRefresh

A Chrome (Manifest V3) extension that automatically refreshes web pages on a
timer. It remembers the pages you've enabled and their refresh intervals, and
it can re-enable itself automatically using **exact URLs**, **glob wildcards**,
or **regular expressions** — with exact URLs always taking precedence over
wildcards.

## Features

- ⏱️ Per-page refresh intervals (in seconds).
- 💾 Filters are stored in `chrome.storage.sync`, so they persist across
  restarts and follow you across signed-in Chrome instances.
- 🔁 Auto-enables itself on any page matching a saved filter.
- 🎯 **Precedence:** an exact-URL filter beats a wildcard/regex filter. Among
  wildcards, the most specific (longest literal) pattern wins.
- 🟢 Toolbar badge shows `ON` when the current tab is being auto-refreshed.

## How matching works

Each filter has a **type**:

| Type       | Example pattern             | Matches                                  |
| ---------- | --------------------------- | ---------------------------------------- |
| `exact`    | `https://jira.mysite.com/issues/?filter=123` | only that exact URL          |
| `wildcard` | `https://jira.mysite.com/*` | any URL under that site (`*` = anything) |
| `regex`    | `^https://jira\..*/browse/` | any URL matching the regular expression  |

When you load a page, AutoRefresh collects every **enabled** filter that
matches the current URL and picks the single best one:

1. **Exact filters win.** A filter that names exactly one URL always beats a
   wildcard or regex match.
2. **Then most specific.** Among the remaining matches, the one with the
   longest literal (non-`*`) text wins.

### Worked example (from the brief)

1. Visit `https://jira.mysite.com/issues/?filter=123`, set the timer to
   **30s**, and click **Enable for this page**. An `exact` filter is saved, so
   every future visit to that URL auto-refreshes every 30 seconds.
2. Edit that filter's pattern to `https://jira.mysite.com/*` and change its
   type to **wildcard**. Now the 30s timer applies to every page on your Jira
   site.
3. Add a second filter that is the `exact` URL of your favorite issue list on a
   **15s** timer. Because exact URLs supersede wildcards, that page refreshes
   every 15 seconds while the rest of Jira stays at 30 seconds.

## Installing (unpacked)

1. Open `chrome://extensions`.
2. Enable **Developer mode** (top-right).
3. Click **Load unpacked** and select this folder.
4. Pin the AutoRefresh icon and click it on any page to configure.

## Files

| File            | Purpose                                                          |
| --------------- | ---------------------------------------------------------------- |
| `manifest.json` | MV3 manifest (permissions, content script, popup, worker).       |
| `match.js`      | Shared matching + precedence logic (used by content & popup).    |
| `storage.js`    | Promise-based wrappers around `chrome.storage.sync`.             |
| `content.js`    | Runs on each page; schedules the reload for the best match.      |
| `background.js` | Service worker; keeps the toolbar badge in sync.                 |
| `popup.html/.css/.js` | The configuration UI.                                      |

## Notes

- Refreshes are driven by the content script's `setTimeout` + `location.reload()`.
  Because a reload re-runs the content script, the timer repeats naturally and
  intervals below 30s work fine (unlike `chrome.alarms`, which is capped).
- Disabling a page from the popup keeps the filter stored (so it's remembered)
  but stops refreshing.
