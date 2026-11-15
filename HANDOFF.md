# Diagnostic handoff — 2026-11-15

The complete change list and known limitations are in [CHANGELOG.md](CHANGELOG.md).
Current versions: managed driver 6.4.0.47, native SonyMTPCamera 1.0.1.22,
Sony ISO plugin 1.1.0. Windows PowerShell is the supported workflow.

The driver, native patch, plugin, installer, and camera-free regression checks
are included in this repository. Build output is ignored under build/ and artifacts/.
The original native source is pinned by build-native-windows.ps1; no separate
native repository was modified. The plugin lives in this same repository.

Physical short-exposure tests passed on an A1, including JPEG/RAW switching,
ISO readback, JPEG saving, and RAW FITS saving. These do not prove that the
historical intermittent download failures or native crashes have been fixed.

The slow laptop processing was reproduced in N.I.N.A.: one-second JPEG captures
completed in 85.94 s at High HFR sensitivity, 10.64 s at Normal, 7.10 s with HFR off.
Normal was selected and HFR/autostretch left enabled. This was a noisy test
scene; real-star detection, focusing and plate solving remain to be checked.

Setup now has an explicit owner and activates above the calling application.
One N.I.N.A. run still spent 31.7 s before showing it. Instrument enumeration and
construction before attributing or fixing that delay.

Next diagnosis should preserve original installed binaries/settings on the
failing machine, repeatedly reproduce short-exposure failures, compare under
identical camera/USB/software conditions, and correlate driver/N.I.N.A. logs
with Windows Application/WER evidence. Do not infer a duration-specific issue.

Always close camera clients before installing. The installer records backups,
hashes and rollback scripts under %PROGRAMDATA%\ASCOM\SonyMirrorless\InstallHistory.
Logs are under %LOCALAPPDATA%\ASCOM\SonyMirrorless\Logs. No automatic crash-dump
collection or cleanup of old log sessions is configured by this update.

Finalization scope requested by the owner: update changelog, commit and push
all session source changes to the GitHub fork. Hosted release publication is
not part of this request.
