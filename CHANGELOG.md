# Changelog

## 1.2.0
* Voice latency notes in the window and the README.
* The debug panel shows the app name and package version read from the installed package.
* The build also sets Unity's bundle version, so `Application.version` matches the package version.

## 1.1.3
* USB install: shows the headset's real error (code, name, reason) with a matching hint, ignores the stale result of a previous install.

## 1.1.2
* USB install: multipart body written the way curl does (unquoted boundary, quoted names); retries the package name without extension. Fixes HTTP 400.

## 1.1.1
* Fixes "The Unity build did not start" when the build folder already exists (`AcceptExternalModificationsToPlayer` removed).
* Build failures are logged with their details.

## 1.1.0
* Renamed to **MRTK Configuration Kit**.
* Section 5 split into 5.a manual installation and 5.b automatic installation over USB (build list, dependencies).

## 1.0.1
* Passthrough section (selected objects and hands as depth-only occluders, restorable).

## 1.0.0
* First version: install, scene, samples and room scan, build, deploy, git ignore.
