# HostSpike: Gate 1

A throwaway WPF app that hosts a live `gvim.exe` window inside an `HwndHost`.
Its only job is to answer one question: **is cross-process hosting of gvim
stable enough to build on?** Nothing here is meant to survive into the real
extension except the lessons.

## Build and run

Requirements: Windows 10 1803 or later, .NET 8 SDK, Visual Studio 2022 (or
just the SDK), and a Windows gvim with `+clientserver`.

```
cd HostSpike
dotnet build
dotnet run -- --gvim "C:\Program Files\Vim\vim91\gvim.exe"
```

Or open `HostSpike.csproj` in VS 2022 and press F5. Set the command line
arguments in the project's Debug properties.

Arguments:

```
HostSpike.exe [--gvim <path>] [--servername <name>] [-- <extra gvim args>]
```

If `--gvim` is omitted it checks `GVIM_EXE`, then `C:\Program Files\Vim\vim*\`,
then `PATH`. Anything after `--` is passed straight to gvim, so
`-- -u NONE` gives you a vanilla Vim for comparison, and `-- somefile.cpp`
opens a file.

Everything is logged to the pane at the bottom and to `hostspike.log` next to
the exe. Copy the interesting lines into `../FINDINGS.md`.

## What it does

1. Creates a plain Win32 child window (the container) that WPF owns.
2. Launches gvim with `--servername`, waits for its main window (class `Vim`).
3. Strips the top-level styles, sets `WS_CHILD`, and `SetParent`s it into the
   container. This is the officially unsupported step.
4. Refits gvim on every container resize, and a few times after launch because
   gvim sizes its own window during startup.
5. Forwards keyboard focus to gvim whenever the container gets it.
6. Polls who actually holds keyboard focus twice a second and logs changes.

## The torture checklist

Work through every item. Record pass or fail and any log lines in
`../FINDINGS.md`. A single hang or lost-focus-forever is a fail for the gate.

Typing and rendering

- [ ] Type in gvim for ten minutes. Does it feel identical to standalone gvim?
- [ ] Your full `_vimrc` loads and your colourscheme, font, and plugins work.
- [ ] `:set lines=50 columns=200` inside gvim. Does gvim fight the container?
      Press **Refit** and note what happens.
- [ ] Are there gaps at the right or bottom edge because gvim snaps to whole
      cells? Cosmetic, but note it.

Resizing and layout

- [ ] Drag the window edges continuously for thirty seconds. No tearing, no
      lag, gvim always fills the container.
- [ ] Maximize, restore, minimize, restore. gvim survives and still has focus.

Focus

- [ ] Click into gvim, then alt-tab away and back. Focus returns to gvim.
- [ ] Click the **WPF focus target** text box, type, then press Tab. Focus
      moves into gvim and typing works.
- [ ] Click **Focus Vim**. The log says whether plain `SetFocus` worked or it
      needed `AttachThreadInput`. Record which.
- [ ] Watch the `[focus]` log lines. Does `focus=` ever point at a window in
      neither process?

Message loop hazards (the real risk)

- [ ] **Modal dialog in 3s**: click it, click into gvim, keep typing. When the
      dialog appears: does gvim still receive keys? Does either process freeze?
      Close the dialog. Does focus return to gvim?
- [ ] **Modeless window in 3s**: same drill.
- [ ] Inside gvim, open a Vim dialog: `:browse e` or `:confirm q` with a
      modified buffer. Does it appear, and does the WPF window stay responsive?
- [ ] Hold a key down in gvim for five seconds. No stutter or dropped repeats.

DPI

- [ ] Drag the window between two monitors with different scaling. Watch for
      `OnDpiChanged` and `WM_DPICHANGED` in the log. Does gvim's text scale, and
      does it still fill the container after the move?
- [ ] Same test with the window maximized on each monitor in turn.

Teardown

- [ ] `:q` inside gvim. The app logs `VimExited` and doesn't crash.
- [ ] **Detach to desktop**. gvim becomes a normal top-level window with a
      frame and keeps working.
- [ ] Close the WPF window with an unmodified buffer. gvim exits cleanly via
      `WM_CLOSE`.
- [ ] Close the WPF window with a modified buffer. Note what gvim does with the
      close request, and that the app kills it after two seconds.
- [ ] Task Manager shows no orphaned gvim afterwards.

Endurance

- [ ] Leave it running with a file open for an hour while you do other work.
      Come back and type. Still fine?

## Known caveats going in

- Microsoft's position is that `SetParent` across processes is unsupported.
  The known side effect is that the two threads' input queues get attached, so
  a blocked message loop in either process can stall the other. The modal
  dialog tests exist to provoke exactly that.
- Expect a brief flash of a top-level gvim window on launch before it gets
  reparented. Fixable later by launching hidden, not worth it for the spike.
- gvim may `SetWindowPos` itself in response to `lines`, `columns`, or
  `guiheadroom`. The delayed refits after launch cover the startup race. If it
  keeps happening during normal use, that's a finding.
- WPF's keyboard handling never sees keys typed into gvim. That's expected and
  is actually what we want for the real extension.
