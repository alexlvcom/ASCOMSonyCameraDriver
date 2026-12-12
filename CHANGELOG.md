# Changelog

## 7.0.0.5 — 2026-12-12

- Add Light, Dark, and System styling to the driver dialogs, with stable text-field backgrounds.

- Expand the near-infinity position range to 0–512 with a starting position of 256. Keep individual moves limited to 128 fine USB steps.
- Keep the USB step controls visible at different Windows display scales and limit the USB step selector to 1–7.

## 7.0.0.3 — 2026-12-06

- Add the upstream **Sony Lens Focuser** ASCOM driver and **Lens Focus** setup tab. **Focus Tools** can send individual USB steps before a focuser is connected.
- Add near-infinity profiles for the Sony FE 50–150 mm F2 GM at 150 mm and the Sony FE 400 mm F4.5 GM OSS. Each profile counts fine moves around the starting focus.
- Queue focus commands with camera polling to prevent USB contention. Report rejected commands and validate focus positions.
- Verify USB lens movement with A7 III and 50–150 mm over Windows WPD, and A7 IV and 400 mm over libusbK. Star-field autofocus still needs testing.

## 7.0.0.1 — 2026-12-06

- Sony ISO 1.3.1 saves the original full-size `.jpg` or `.HIF` from N.I.N.A. snapshots. Select JPEG or HEIF on the camera and use image size L. HEIF preview decoding uses the Windows HEIF and HEVC extensions.
- Switch the camera to the capture format and request original-size USB transfers when the camera reports 2M. Restore both settings after capture. Support JPEG and RAW switching on older cameras that expose Sony's legacy compression property.
- Scan when setup opens and list only cameras found by the latest scan. Select a sole camera automatically and show the scan status on its own line. The native driver reads the model from Windows and uses the USB transport bound to the camera.
- Verify the shutter setting before release when automatic exposure control is enabled. Report capture errors to N.I.N.A. and limit the wait for old frames in the camera buffer.
- Physical checks covered A7 III JPEG and RAW via Windows WPD, A7 IV HEIF and RAW via libusbK, and A7R V full-size JPEG and RAW with the camera's remote transfer setting at 2M.

## 7.0.0.0 — 2026-12-06

- Driver setup opens immediately and can refresh the list of cameras in the background. Set a custom camera name or use the detected Sony model for `$$CAMERA$$`.
- Added `$$SONY_ISO$$` as an explicit name for the Sony ISO value already available through `$$GAIN$$`.
- FITS files include `SONY` keywords for Sony capture settings and an embedded export of the EXIF and MakerNotes available from the ARW header.
- Restore the saved ISO selection in N.I.N.A.'s Default gain dropdown after the Sony gain list repopulates on reconnect.
- Native 1.0.1.30 enables the Sony libusbK transport. The ILCE-1 connected in 654 ms after Windows rediscovered it following a camera power cycle and USB reconnect. The fast path requires the separate Sony USB driver. Microsoft WPD remains available as a fallback and took about 31 seconds on first connection.
- Sony ISO plugin 1.3.0 displays **Sony Mirrorless Camera** in N.I.N.A. and retains its existing equipment ID. After connection it displays the camera name or configured override.
- Added `$$SONY_FSTOP$$`, `$$SONY_FOCAL_LENGTH$$`, `$$SONY_RAW_TYPE$$`, `$$SONY_RAW_BITS$$`, lens-correction state and decoded RAW histogram-peak patterns. The plugin reads per-capture ARW header metadata with ExifTool when installed.
- Validated a real ILCE-1 frame with an electronic FE 50–150mm lens: F2.8, 128mm, Uncompressed RAW, 14 bits, lens corrections Off. The N.I.N.A. adapter and image-save event received the matching patterns. With no lens, F-stop and focal length were empty.

## 6.4.0.50 — Local test build

- First packaged fast USB prototype and F-stop pattern. Superseded by 7.0.0.0.

## 6.4.0.49 — Local test build

- Sony ISO 1.2.2 uses the connected camera model for the built-in N.I.N.A. camera name and `$$CAMERA$$` pattern. The driver setup can override the model with a custom name.
- Show the saved camera immediately in setup. Refresh and first-time discovery check connected cameras in the background.

## 6.4.0.48 — 2026-12-05

- Pass the original camera filename through the native companion and ASCOM driver.
- Sony ISO 1.2.1 adds the $$SONY_FILENAME$$ file pattern in N.I.N.A. It uses the camera filename without its extension for each exposure, including original JPEG snapshots.
- Verified in N.I.N.A. 3.2 with a Sony ILCE-1. The camera reported `A1109965.JPG` and the saved JPEG included `A1109965` in the configured pattern.

## 6.4.0.47 — 2026-11-15

This entry covers today's diagnostic builds 6.4.0.43–6.4.0.47, native companion
1.0.1.22, and Sony ISO plugin 1.0.0–1.1.0.

### RAW science frames and JPEG snapshots

- Added independent RAW and full-resolution JPEG readout modes. N.I.N.A. can use
  JPEG for snapshots and RAW for sequences without a custom N.I.N.A. build.
- Added automatic camera RAW/JPEG selection, setting readback, and restoration
  after download, cancellation, handled errors, and disconnect. Older cameras
  without the separate format property retain the existing RAW path.
- Added managed JPEG decoding into monochrome ASCOM pixels. JPEG source data is
  8-bit, scaled to the configured RAW numeric range; scaling adds no precision.
- Preserved full image geometry and physical pixel size. Reject undersized JPEGs
  rather than reporting an incorrect plate-solving scale. Use camera JPEG size L.
- Reduced JPEG conversion copies and avoided native full-frame RGB expansion.
- Retained the original compressed JPEG and exposed it through `Sony.GetLastJpeg`.

### Sony ISO plugin 1.1.0

- Added **Sony Mirrorless (ISO)** to N.I.N.A.'s camera chooser. Gain controls in
  camera settings, Imaging, and the sequencer display actual camera ISO numbers.
  ISO 2500 replaces ASCOM gain index 18; ISO 0 means AUTO.
- Read the supported ISO list from the driver and map selected ISO values back
  to the correct ASCOM gain index. Existing sequences/templates require manual
  conversion of saved gain indexes to ISO numbers.
- Fixed camera discovery through N.I.N.A.'s non-generic MEF provider contract and
  the concrete gain-list type expected by N.I.N.A.'s UI converter.
- Save JPEG snapshots as the original camera `.jpg`, including color and EXIF,
  instead of a roughly 100 MB FITS. Keep N.I.N.A.'s save switch, destination, and
  filename pattern. Do not change global science-image format settings.
- Added collision-safe atomic JPEG writes and cancellation handling. Explicit
  format exports and RAW captures retain N.I.N.A.'s normal saving behavior.

### Capture checks and diagnostics

- Added always-on session logs under `%LOCALAPPDATA%\ASCOM\SonyMirrorless\Logs`,
  independent of ASCOM Trace. Include UTC timestamps, PID, managed thread ID,
  memory usage, driver version, process architecture, capture settings, native
  call entry/return values, status changes, and conversion exceptions.
- Rotate each session at about 10 MiB, retaining one previous segment. Suppress
  logger failures so a disk/access error does not interrupt imaging.
- Check native capture/status/cancellation results and requested BULB/ISO
  readback. Report failed captures as `cameraError` and conversion failures as
  Failed instead of leaving the image in Reading.
- Validate native image pointers, dimensions, byte counts, modes, and JPEG size
  before conversion. Make RAW/RGB buffers instance-owned and guard image access
  before the first successful exposure.
- Correct disconnect's invalid-handle check and release native image metadata.
- Match the current native ImageInfo ABI, including metadata fields. Remove the
  obsolete `RefreshPropertyList` import that caused connection errors with the
  installed native library.

### Native companion 1.0.1.22

- Added a reproducible patch/build against the pinned upstream `workerThread`
  source at `21f469f6d2e9516ec4896eaa0ec9c45c4e96d92d`.
- Request Sony protocol 3.00 to expose the camera file-format property.
- Bounds-check property descriptors and safely skip newer scalar/string/array
  types. Reject truncated descriptors and invalid lengths/counts.
- Handle absent properties without a null dereference. Use direct ISO/shutter
  writes when the camera advertises READ_WRITE access, including extended ISO.
- Preserve the tested LibRaw/turbojpeg dependencies and x86/x64 ABI. Do not mix
  this managed build with the older upstream master native ImageInfo layout.

### Windows build, installer, and setup dialog

- Build signed Release assemblies using pinned Roslyn 4.14.0 and .NET Framework
  4.0 reference assemblies. Verify the original strong-name public key token and
  signature. Target full Framework 4.0 because installed ASCOM utilities depend
  on System.Web.Extensions; remove the unused SRFCodecLib COM reference.
- Added Windows build/package scripts and an Inno Setup update installer with
  managed/native x86/x64 files, optional Sony ISO plugin, dependency checks,
  payload hashes, and Microsoft-signed VC++ runtime prerequisites.
- Back up installed files and ASCOM settings before replacement. Preserve USB
  configuration, register COM in both architectures, verify activation/native
  exports/signatures, and provide a documented rollback command.
- Fixed PowerShell 5.1 JSON manifest enumeration and installer error reporting.
- Open setup as an owned dialog centred over the calling application and activate
  it when shown. Avoid leaving it behind N.I.N.A. or permanently above other apps.

### Verification and remaining limits

- Passed x86/x64 image conversion, malformed-layout rejection, isolated-buffer,
  JPEG dimension/scaling, native export/ABI, and native descriptor parser checks.
- Passed plugin ISO mapping, interface dispatch, MEF discovery, N.I.N.A. UI
  converter, and original-JPEG save/collision/cancellation checks.
- Tested Sony A1 short exposures through direct ASCOM and N.I.N.A., including
  automatic JPEG/RAW switching, ISO readback, original JPEG saving, and RAW FITS.
  A 30-frame short-exposure series with the original driver also completed;
  successful series do not establish that the historical failure is fixed.
- On the tested A1, direct two-second JPEG captures took 3.77–3.86 seconds and
  RAW captures took 6.09–6.10 seconds, excluding N.I.N.A.'s full UI pipeline.
- On the slower laptop, a one-second JPEG took 85.94 seconds with HFR sensitivity
  High, 10.64 seconds with Normal, and 7.10 seconds with HFR off. High spent about
  79 seconds preparing/analyzing the image; actual JPEG disk writing took 0.01 s.
  Normal was left selected. Validate faint-star detection on real sky images.
- The original intermittent **Camera download failed** and N.I.N.A. crash remain
  unproven as fixed. Their cause still requires reproducible failures and matching
  driver/N.I.N.A./Windows crash evidence. Managed checks cannot prevent every
  native crash or invalid-pointer fault.
- Plate solving and autofocus quality with JPEG remain unverified. JPEG is lossy,
  processed test data, not linear science data for calibration/stacking.
- Setup took about 31.7 seconds before display in one N.I.N.A. run. The slow
  enumeration/construction operation has not yet been isolated or optimized.
- Logs do not yet clean up old sessions. A process crash or disconnected camera
  can prevent camera-format restoration. N.I.N.A.'s ImageSaved event can retain
  the global FITS enum even when the actual snapshot path ends in `.jpg`.
