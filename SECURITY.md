# Security

## What the kit does on your machine
* It runs inside the Unity editor, on your machine, with your user rights. It copies packages into your project's `Packages/` folder,
  changes project settings, starts MSBuild (Visual Studio) to compile your own build, and writes a `.gitignore` block if you ask.
* **Network**: the only network traffic the kit creates is to the headset's Device Portal at `http://127.0.0.1:10080` (the USB
  tunnel to a HoloLens plugged into the same PC), and only when you press *Install on the headset*. There is no telemetry, no
  analytics, no update check and no call to any server of the author.
* **Device Portal password**: typed in the window, kept in memory for the editor session, sent only as HTTP Basic authentication
  to `127.0.0.1` over the USB tunnel, and **never written to disk or logged**. The user name is remembered in
  `UserSettings/HoloKitSettings.json` (not committed by the usual Unity `.gitignore`). It is forgotten when Unity reloads its scripts or closes.
* **Packages**: the third-party packages in `Payload~/` are unmodified copies; compare them with `Payload~/SHA256SUMS.txt`
  or with the original releases listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Reporting a vulnerability
Please do **not** open a public issue. Use GitHub's private reporting: *Security > Report a vulnerability* on this repository.
You will get an answer as soon as possible.
