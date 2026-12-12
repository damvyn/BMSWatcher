# Adding a battery

Only the JBD protocol is supported today. The brand on the case rarely tells you the protocol, because vendors buy in
BMS boards and change them between batches. Identify the board first; the code follows from that.

## 1. Try it as it is

Ask the owner to close the vendor's phone app, then run BMSWatcher and look for the battery in the picker.

- **Listed, and the values match the vendor's app:** it speaks JBD. Add it to the tested list in `README.md` and stop.
- **Listed, but no values or wrong ones:** it shares JBD's service id (`ff00`) with a different protocol. Continue.
- **Not listed:** the picker shows only devices advertising `ff00`. Continue.

Done when you know which of the three applies.

## 2. Identify the protocol

Scan for all nearby Bluetooth LE devices and record the battery's advertised name, service ids and manufacturer data.
A throwaway Python script using `bleak`, kept outside this repository, is quickest. Confirm with the owner which device
is theirs; neighbours' devices show up too.

Match it against the drivers in [aiobmsble](https://github.com/patman15/aiobmsble) (`aiobmsble/bms/*.py`), which cover
many vendors. Each driver's `matcher_dict_list` gives names and addresses, and `uuid_services`, `uuid_rx` and `uuid_tx`
give the connection details. An unlisted name can still use a listed protocol: the first battery supported here did,
and was recognised by its service id and board name.

Done when one documented protocol accounts for both the name and the service ids. If none does, report what you found
to the owner and stop: sending guessed commands to a BMS is not safe.

## 3. Read it once

Get the owner's agreement, then use the throwaway script to connect, send only the documented status query, and print
the raw response and decoded values. Ask the owner to compare them with the vendor's app while the battery is
discharging, and while charging if possible. The two apps have to take turns connecting.

Retry an unanswered query before concluding anything: a BMS can miss the first one after connecting.

Done when voltage, current (including its sign), remaining Ah, capacity and charge % all agree with the vendor's app,
and you have saved the raw frames.

## 4. Implement it

JBD is currently wired in directly, so the second protocol is the moment to add an interface. These places know about it
(`Core` is `src/BMSWatcher.Core`, `App` is `src/BMSWatcher.App`):

| Where | What is JBD-specific |
|---|---|
| `Core/JbdProtocol.cs`, `Core/JbdFrameAssembler.cs` | ids, query, framing, checksum, decoding |
| `App/BleBattery.cs` | one service, one notify and one write characteristic, one query per reading |
| `App/BatteryScanner.cs` | lists only devices advertising the JBD service |
| `Core/AppSettings.cs` (`BatteryDevice`) | does not record a protocol |

Shape the interface around what the two real protocols need. Some need several queries per reading. Store the protocol
in `BatteryDevice`, defaulting to JBD so that existing settings still load. A battery that only broadcasts its state,
without connections, fits behind `IBatteryConnector` instead.

`BatteryMonitor`, `TimeEstimator`, `LowChargeAlert` and the windows use only `BatteryReading`, so they should not need
to change. If one seems to, recheck the decoding first.

aiobmsble is Apache 2.0 and this project is MIT. Write the decoder from the protocol facts; if you translate its code
directly, keep its copyright and licence notice.

Test the decoder with the frames from step 3, as `JbdProtocolTests` does: a whole frame, a frame split across
notifications, and a corrupted one. Replace any serial number or address in them and recompute the checksum.

Done when the new tests and all existing ones pass, with the existing JBD expectations unchanged.

## 5. Check it on the real battery

Run the app and confirm each of these with the owner:

- the picker lists the battery, and values match the vendor's app
- hiding the window lets the vendor's app connect within a minute
- moving the laptop out of Bluetooth range greys the values, and they recover on return
- charging shows "to full", and discharging shows "left"

Done when each is confirmed or reported as untested. Then add the battery to the tested list in `README.md`, with the
vendor, model and BMS name.
