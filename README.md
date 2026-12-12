# BMSWatcher

A Windows tray app that shows the state of a 12 V LiFePO4 battery with a JBD (Jiabaida) Bluetooth BMS,
such as the Eco-Worthy 12V 100Ah. It shows charge, power draw and time remaining in a small always-on-top window.

It only reads. The code contains a single Bluetooth command, the "report status" query, and cannot change battery settings.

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
dotnet publish src/BMSWatcher.App -p:PublishProfile=SingleExe    # writes publish/BMSWatcher.exe
```

Day to day, run the development build:
`src/BMSWatcher.App/bin/Debug/net11.0-windows10.0.19041.0/BMSWatcher.exe`. "Start with Windows" points at whichever
copy is running, so keep the project folder in place. Exit the app before rebuilding, because Windows locks running files.

The published single .exe is unverified: Smart App Control blocks it because it is unsigned, so its startup fix
(see the comment in `SingleExe.pubxml`) has never been run. Sign it, then test it, before relying on it.

- `src/BMSWatcher.Core`: protocol, time estimate, alert, settings and polling. No Windows dependencies.
- `src/BMSWatcher.App`: Bluetooth, tray icon and windows.
