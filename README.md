# BMSWatcher

A Windows tray app that shows the state of a 12 V LiFePO4 battery with a JBD (Jiabaida) Bluetooth BMS,
such as the Eco-Worthy 12V 100Ah. It shows charge, power draw and time remaining in a small always-on-top window.

It only reads. The code contains a single Bluetooth command, the "report status" query, and cannot change battery settings.

## Status

Tested with one battery so far:

| Battery | BMS name | Protocol |
|---|---|---|
| Eco-Worthy LiFePO4 12V 100Ah Bluetooth | `DP04S007L4S100A` | JBD |

Other batteries with a JBD BMS may work. Charging has only been checked briefly. Loss of
Bluetooth range and sleep/wake have not been tested yet.

This is an unofficial project, not affiliated with Eco-Worthy or JBD. Do not rely on it for safety: protecting the
battery is the job of its BMS.

## Other batteries

To add a battery that uses a different BMS, follow [docs/adding-a-battery.md](docs/adding-a-battery.md). If you use
Claude Code, open this folder and say *"Add support for my battery"* with its make and model; `CLAUDE.md` points it to
the same guide.

## Install

Download `BMSWatcher.zip` from the [latest release](https://github.com/damvyn/BMSWatcher/releases/latest), extract it to a
folder you will keep, and run `BMSWatcher.exe` from there. The .exe is unsigned, so Windows may still warn about it or
block it; the release notes explain what to do.

## Use

- **Left-click** the tray icon to show or hide the window. Drag the window to move it.
- **Right-click** for Pause, Settings, Start with Windows and Exit.
- While the window is visible, the app stays connected and reads every 2 seconds. While hidden, it connects
  once a minute and then lets go, so the battery's phone app can connect. Pause releases the battery completely.
- Grey values are not current; their age is shown next to them.
- One notification appears when charge drops to 20% (adjustable), and again only after it has risen 5 points above that.

Settings are stored in `%APPDATA%\BMSWatcher\settings.json`.

## Develop

Needs the .NET 11 SDK.

```
dotnet test tests/BMSWatcher.Core.Tests
dotnet run --project src/BMSWatcher.App
dotnet publish src/BMSWatcher.App -p:PublishProfile=SingleExe    # writes publish/BMSWatcher.exe and .zip
```

Day to day, run the development build:
`src/BMSWatcher.App/bin/Debug/net11.0-windows10.0.19041.0/BMSWatcher.exe`. "Start with Windows" points at whichever
copy is running, so keep the project folder in place. Exit the app before rebuilding, because Windows locks running files.

The published single .exe starts and reads the battery. It is unsigned, and Smart App Control judges each file
separately, so it may block a new build even though it allowed an earlier one. Run the exact file you are going to
release, and attach only `BMSWatcher.zip` to the release. If it blocks the test DLL, rely on the GitHub Actions run,
which tests every push to `master`.

- `src/BMSWatcher.Core`: protocol, time estimate, alert, settings and polling. No Windows dependencies.
- `src/BMSWatcher.App`: Bluetooth, tray icon and windows.

## Credits

[aiobmsble](https://github.com/patman15/aiobmsble) (Apache 2.0) was the reference for how the JBD protocol works.

## Licence

[MIT](LICENSE)
