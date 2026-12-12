# BMSWatcher

Windows tray app that monitors a battery's BMS over Bluetooth LE. `README.md` covers what it does and how to build it.

**Adding or diagnosing support for another battery or BMS vendor?** Follow `docs/adding-a-battery.md` from step 1,
before writing code.

## Read-only

The app is read-only, and that is a safety property: a wrong write can change protection limits on a battery that can
start a fire. Send a BMS only queries that a documented source identifies as reads. Keep each query a fixed constant in
its protocol class, so the codebase has no general way to build a command.

## Design rules

- Protocol, estimates, alerts, settings and polling go in `BMSWatcher.Core`, which stays free of Windows APIs so it can
  be unit tested. Bluetooth and UI go in `BMSWatcher.App`.
- `BatteryReading.Current` is positive while charging and negative while discharging, whatever the vendor's convention.
- The window shows old values only in grey with their age. A failed read must never look live.
- New fields in `AppSettings` and `BatteryDevice` need defaults, so existing `settings.json` files still load.

## Gotchas

- A BMS usually accepts one connection and stops advertising while connected. If a scan finds nothing, first close the
  vendor's phone app and exit or pause BMSWatcher.
- Exit the app from its tray menu before building: it locks its own files. Starting a second copy only brings the
  running one forward, so an old copy can make a new build look unchanged.
- If Windows reports that Application Control or Smart App Control blocked a file, tell the owner and let them decide.
- This repository is public. Keep Bluetooth addresses, serial numbers and `settings.json` out of commits.
