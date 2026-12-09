# DisplayFollow

A Windows utility that opens each new window on the monitor you're using, instead of the one the app last remembered.

Many apps reopen where they were last closed. Click an app on monitor 1 while it remembers monitor 2, and it opens on monitor 2. DisplayFollow moves it to monitor 1 as soon as the window appears.

- **Choose how the monitor is picked:** the monitor where you launched the app (the default), the monitor under your mouse cursor, or the monitor of your last active window.
- **Set rules per app:** pin an app to a specific monitor, or leave it alone.
- **Keep or centre the position:** a moved window keeps its relative position, or is centred.
- **Stays out of the way:** runs in the system tray, and can start with Windows.

Requires Windows 10 or 11 and runs as administrator, which it needs to watch for new processes and to move windows from other administrator apps. Built with .NET 10 and Avalonia 12.

## Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 10 or 11.

```powershell
dotnet build -c Release
dotnet test
dotnet run --project src/DisplayFollow -c Release      # UAC prompt appears: the app requires admin
```

Single-file exe:

```powershell
dotnet publish src/DisplayFollow -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Visual Studio has to be started as administrator to debug it, because the manifest requires elevation.

### Tests

The tests use xUnit v3 on Microsoft Testing Platform. `global.json` only tells `dotnet test` to use that runner; it doesn't pin an SDK version. Test Explorer needs Visual Studio 17.14 or later.

```powershell
dotnet test                                             # run all tests
dotnet test --coverage --coverage-output-format cobertura   # with code coverage
dotnet run --project tests/DisplayFollow.Core.Tests     # the test project is also a runnable exe
```

GitHub Actions (`.github/workflows/ci.yml`) builds in Release and runs these tests on Windows for every push to `master` and every pull request.

## How it works

1. **It notices launches.** A kernel process-start trace (WMI `Win32_ProcessStartTrace`, which needs admin) records which monitor your mouse was on the instant each process starts.
2. **It notices new windows.** System-wide WinEvent hooks fire when any top-level window is shown or uncloaked (Store apps).
3. **It decides.** `WindowRouter` (in `DisplayFollow.Core`) checks each window:
   - It filters out the shell, tooltips, dialogs, tool windows and its own windows.
   - It applies your app rules.
   - It works out the target monitor and leaves the window alone if it's already there.
   - Launchers (Steam, JetBrains Toolbox, etc.) resolve to where *you* clicked, by walking up recently started parent processes.
4. **It moves.** By default the window keeps its relative position and exactly the same size, like dragging it there by hand (or it is centred, if you pick Centred under Window Position). If the monitors use different display scaling, Windows tells the app and the app rescales itself, just as after a manual drag. A window bigger than the target's work area is shrunk in proportion to the two monitors, so one that filled 80% of a 1440p screen fills about 80% of a 1080p one, rather than being stretched to fill it. Maximized windows are re-maximized on the target.
5. **It corrects windows that move back.** If an app restores its saved position right after opening, the window is moved back once within the "Correct windows that move back" time (1.5 s by default).

### Why admin

Windows' User Interface Privilege Isolation stops a normal process from moving windows that belong to elevated processes. Running elevated lets DisplayFollow manage admin apps (regedit, installers, games run as admin), and it is also required for the process-start trace.

"Start with Windows" uses a Task Scheduler task with *Run with highest privileges*. The Run registry key can't start an app that requires admin, and the task avoids a UAC prompt at every sign-in. The task is created straight through the Task Scheduler API, so no task file is written to disk.

**Install it somewhere only administrators can write to, such as `C:\Program Files\DisplayFollow`.** The app runs with administrator rights, so if its exe sits in a folder your normal programs can modify (your Desktop or Downloads, say), another program could replace the exe and be run elevated. DisplayFollow logs a warning at start-up when it runs from your user folder.

## Settings

Changes save automatically.

### Monitor Selection Behaviour

Decides which monitor a new window opens on.

| Option | What it uses |
|---|---|
| **Monitor Where App Was Launched** (default) | The monitor where you launched the app, such as by clicking its taskbar button, Start menu entry or desktop icon. The window opens there even if you move your mouse while the app loads. If the launch can't be tracked, it uses the monitor under the mouse cursor when the window appears. |
| **Monitor Under Mouse Cursor** | The monitor the mouse is on when the window appears. If you move the mouse to another monitor while the app loads, the window follows it. |
| **Monitor Where Last Active Window Was** | The monitor of the last active window, wherever the mouse cursor is. Useful for keyboard shortcuts and launchers such as Win+R or PowerToys Run. If there is no previous window, it uses the monitor under the mouse cursor. |

### Window Position

How a moved window is placed on the target monitor. Its size is kept, except that a window bigger than the target's work area is shrunk to fit.

- **Previous Position** (default): keeps the window's position relative to its old monitor, so a window in the top-left corner stays in the top-left corner.
- **Centred**: puts the window in the centre of the target monitor.

### Timing

- **Wait before moving a new window** (default 120 ms): a short pause so the app can finish setting its initial position. Increase it if windows move too early or flicker between monitors.
- **Correct windows that move back** (default 1.5 s): some apps restore their saved position after opening. DisplayFollow watches the window for this long after moving it and moves it back once if the app changes its position.

### Application Behaviour

- **Window Monitoring** (enabled by default): watches for new windows and moves them. Disable it to leave windows where Windows puts them. The tray menu has the same switch.
- **Start with Windows**: starts DisplayFollow at sign-in through a Task Scheduler task that runs with administrator privileges, so there's no UAC prompt each time.
- **Keep Running in System Tray** (on by default): closing the window leaves DisplayFollow running in the tray. Turn it off to exit when the window is closed.

### Log Level

Sets how much detail goes to the log file and the Activity page. Each level includes the ones listed after it.

| Level | Records |
|---|---|
| Debug | Every decision, such as why a window was moved or left alone |
| Information (default) | Moved windows, display changes and start-up details |
| Warning | Problems and situations that limit what DisplayFollow can do |
| Error | Failures that stop an operation completing |

The bottom of the Settings page shows whether DisplayFollow is running as administrator and where the settings file is.

## App Rules

Apps open according to your Monitor Selection Behaviour unless a rule overrides it. Rules are checked top to bottom, and the first match wins.

Each rule has these columns:

- **Application (Process Name)**: matches the process name, for example `chrome`, `steam*` or `note?ad`. `.exe` is optional and matching is case-insensitive. `*` matches any run of characters and `?` matches one.
- **Window Title Contains**: optional text the window title must contain. Leave it empty to match any title.
- **Placement**: what to do with the app (below).
- **Monitor**: the monitor to use, shown by name with its number. Only used by *Always Use Selected Monitor*.
- **Enabled**: turns the rule on or off without deleting it.

Placement options:

- **Monitor Where Launched**: same as an app with no rule. Useful to exempt one window title from a broader rule.
- **Always Use Selected Monitor**: always opens on the monitor chosen next to it. If that monitor is unplugged, it shows as "Monitor N (not connected)" and the app opens on its launch monitor until the monitor is back.
- **Keep Current Position**: DisplayFollow leaves the app alone.

## Tray menu

Click the tray icon to open the window. Right-click it for **Open DisplayFollow**, **Window Monitoring** (ticked when enabled; click to enable or disable) and **Exit**. Everything else is in the window.

The window opens centred on the monitor where you clicked the tray icon, sized to fit that screen. If you maximized it before closing it to the tray, it comes back maximized. The window opens at 1280 × 740, which is also its minimum, and shrinks to fit smaller screens such as a 1366 × 768 laptop.

## Files

| What | Where |
|---|---|
| Settings | `%LOCALAPPDATA%\DisplayFollow\settings.json` |
| Logs (daily, 14 days kept, 10 MB cap) | `%LOCALAPPDATA%\DisplayFollow\logs\` |

A corrupt settings file is backed up as `settings.json.corrupt-<timestamp>`, and defaults are used. Set **Log level** to Debug to see every decision, including windows that were left alone and why. Window titles can contain private details such as document names, so they are only written to the log at the Debug level. Levels are Debug, Information (default), Warning and Error; each includes the ones after it.

## Releases

Merge your changes to `master`, make sure you are on the up-to-date `master` branch, then push a tag:

```powershell
git checkout master
git pull
git tag v1.3.0
git push origin v1.3.0
```

`.github/workflows/release.yml` runs when a `v*` tag is pushed. It tests the code, publishes a self-contained single-file `win-x64` build, and attaches the zip to a new GitHub release with notes generated from the pull requests merged since the previous release. The release is built from the commit the tag points to, so tag after the merge, from the latest `master`.

The version number shown in the app is `<Version>` in `Directory.Build.props`, shared by every project. Change it before you tag so the two match.

Package versions are kept in `Directory.Packages.props`, and settings shared by every project, including the version, are in `Directory.Build.props`.

## Project layout

```
src/DisplayFollow.Core        Platform-free logic: geometry, monitor lookup, placement,
                              rules, launch tracking, window filter, router, settings
src/DisplayFollow             Windows + UI: Win32 interop, WinEvent hooks, WMI watcher,
                              Task Scheduler, Serilog, Avalonia views/view models, tray
tests/DisplayFollow.Core.Tests  xUnit v3 tests for the core (runs on any OS)
```

All Windows-specific code sits behind three small interfaces (`IMonitorProvider`, `ICursorProvider`, `IWindowApi`), so the routing logic is fully unit tested with fakes.

## Checking the Windows layer by hand

The unit tests cover the logic with fakes, but not the Win32 calls themselves. After changing anything under `src/DisplayFollow/Platform`, run the app and check:

- The Overview page shows each monitor's model name.
- Opening Notepad on the other monitor moves its window there, and the Recent Window Moves list names the program (for example "Notepad").
- A maximized window is re-maximized on the target monitor.
- With the log level on Debug, a skipped window shows its title and the reason it was skipped.
- Turning "Start with Windows" on and off creates and removes the `DisplayFollow` task in Task Scheduler.

## UI

The dark theme uses blue-slate surfaces rather than flat black. Each monitor has its own signal colour (amber, periwinkle, mint, pink) that follows it everywhere: map, move list and rules.

- **Overview** has a to-scale map of your displays, labelled with each monitor's model name (read from its EDID, as in Windows Settings). It updates by itself when you connect, remove or rearrange a display. When a window is moved, a dashed ghost marks where it would have opened, and an arc draws it to where it landed. **Recent Window Moves** lists the last 40 moves with the program's friendly name (for example "Notepad++") and the reason in plain words, such as "Moved the window from DELL U2417H to ROG PG279Q because the application was launched from that monitor." The other reasons are "your mouse cursor was on that monitor when the application opened", "the application's last active window was on that monitor" and "an app rule assigns it to that monitor". Banners appear if DisplayFollow isn't elevated, if launch tracking is unavailable, or if only one display is connected.
- **App Rules** is described above.
- **Activity Log** shows what happened this session (up to 1,000 entries) with Time, Level, Source and Message columns. Filter with the level chips and the search box, clear the view, or open the log folder. The chips are cumulative: Debug shows Debug and above, Information shows Information and above, and so on; All shows everything. Debug messages only exist when Log Level in Settings is Debug.
- **Settings** is described above. It sits at the bottom of the sidebar, below a divider, apart from the other three pages.

## Icon

`src/DisplayFollow/Assets/icon.png` is the 512 × 512 source image. `icon.ico` next to it holds sizes from 16 to 256 px, each drawn separately so the small taskbar sizes stay sharp. 256 px is the largest size the Windows icon format and Explorer use, so the 512 px version lives in the PNG rather than the .ico.

## Known limits

- Fullscreen exclusive games manage their own display and aren't moved.
- The very first window of an app that was already running before DisplayFollow started has no launch record, so the mouse position is used.
- UAC prompts and the lock screen live on the secure desktop, which no app can touch.
