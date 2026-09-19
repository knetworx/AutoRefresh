# Findings

Running log of what was verified for the hosted-gvim Visual Studio design.
Each gate gets a verdict. Paste log lines rather than paraphrasing them.

## Environment

| Item | Version |
| --- | --- |
| Windows | |
| Visual Studio 2022 | |
| Visual Assist | |
| gvim (`:version` first line) | |
| gvim features checked | `+clientserver` `+channel` `+job` `+textprop` `+popupwin` |
| Monitors and scaling | |

## Gate 1: cross-process hosting (HostSpike)

Verdict: _pending_

| Check | Result | Notes |
| --- | --- | --- |
| Typing feels native | | |
| vimrc, colours, plugins load | | |
| Continuous resize | | |
| Maximize / minimize / restore | | |
| Alt-tab away and back | | |
| Tab from WPF text box into gvim | | |
| SetFocus path (direct or AttachThreadInput) | | |
| Modal dialog while gvim focused | | |
| Modeless window while gvim focused | | |
| Vim's own dialogs (`:browse e`) | | |
| Held key, no stutter | | |
| Cross-monitor DPI change | | |
| `:q` from inside gvim | | |
| Detach to desktop | | |
| Close app, clean buffer | | |
| Close app, modified buffer | | |
| No orphaned gvim | | |
| One hour endurance | | |

Log excerpts:

```
```

## Gate 2: channel and buffer mirroring

Verdict: _not started_

## Gate 3: MEF inventory

Verdict: _not started_

## Gate 4: programmatic completion

Verdict: _not started_

## Gate 5: overlay inside VS

Verdict: _not started_

## Gate 6: end to end

Verdict: _not started_
