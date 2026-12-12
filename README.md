# ASCOMSonyCameraDriver

ASCOM Driver for Sony Cameras

See [CHANGELOG.md](CHANGELOG.md) for release history.

## Sony lens autofocus in N.I.N.A.

1. Set the lens AF/MF switch to **AF** and the camera focus mode to **MF**.
2. In **Sony Mirrorless Setup → Lens Focus**, enable the lens focuser and select your lens profile. **Focus Tools** can send individual near and far USB steps before you connect the focuser.
3. Set the 50–150 mm lens to **150 mm** for its near-infinity profile. Set the 400 mm lens focus limiter to **FULL**. Pre-focus on a bright star for either profile.
4. Connect the Sony camera first, then choose **Sony Lens Focuser** in N.I.N.A. Each near-infinity profile starts at position 256 of its software range of 0–512. Each move can send up to 128 fine USB steps. The numbered positions do not correspond to physical lens stops. Disconnect the focuser before adjusting either ring, then pre-focus and reconnect.
5. Run autofocus using **Star HFR**. N.I.N.A. takes exposures at different lens positions and looks for the smallest HFR. Start close to the sharpest focus with enough travel on both sides. Check that the samples cover both sides of the measured minimum.

Indoor tests confirmed USB movement on the A7 III with the 50–150 mm lens at 150 mm and on the A7 IV with the 400 mm lens. The near-infinity profiles estimate position by counting USB steps from the starting point. A star-field test with the A7 IV and the 400 mm lens also completed autofocus in N.I.N.A. Extended sequence testing and other zoom positions remain unverified.

The original full-range profiles use up to seven calibrated Sony command sizes. The upstream learning procedure measures how many commands of each size traverse the lens. It includes the fractional last move. See the [original calibration instructions](https://github.com/dougforpres/ASCOMSonyCameraDriver/wiki/Learning-a-new-Lens) and [N.I.N.A. autofocus guide](https://nighttime-imaging.eu/docs/master/site/advanced/autofocus/).

## Windows release 7.0.0.5

Driver 7.0.0.5 includes Sony ISO plugin 1.3.1 as an optional component. N.I.N.A.'s
camera chooser shows **Sony Mirrorless Camera**. The plugin keeps the same equipment ID,
so saved profiles still refer to it. The ASCOM driver also works with other
ASCOM applications.

The plugin adds file patterns for ISO, the original Sony filename, F-stop, focal
length, RAW compression type, RAW bit depth, lens corrections and RAW histogram
peak. See [the pattern list](NinaSonyIso/README.md#sony-lens-aperture). RAW
metadata requires ExifTool. FITS headers include the Sony settings and the
available EXIF and MakerNotes under the `SONY` prefix. See [FITS fields](NinaSonyIso/README.md#sony-metadata-in-fits).

On the camera, select **PC Remote** or **Remote Shooting** as the USB connection
mode. The driver uses Microsoft WPD or the separate Sony libusbK USB driver
from Camera Remote SDK 2.02, depending on which Windows has bound to the camera.
The libusbK path requires a 64-bit ASCOM client. Switch the Windows USB driver
separately from the ASCOM installer.
See [Sony USB connection performance](SONY-USB-CONNECTION-PERFORMANCE.md)
for the measurements and steps to restore WPD.

## Camera name and setup

The driver and Sony ISO use the connected model for N.I.N.A.'s
`$$CAMERA$$` file pattern. To use a custom name, open **Equipment → Camera →
Sony Mirrorless Camera → Setup**, clear **Camera name: Automatic**, enter
the name, and choose **OK**. The next connection will use that name.

Setup scans for cameras when it opens. The list shows the cameras from that
scan. Click **Refresh** after swapping cameras.

## Windows driver 6.4.0.48 and Sony ISO 1.2.1

Select **Sony Mirrorless (ISO)** in N.I.N.A. 3.2 and add `$$SONY_FILENAME$$`
to **Options → Imaging → File settings → Image file pattern**. The token uses
the camera filename without its extension for the current exposure. A Sony
JPEG named `A1109965.JPG` can save as `0000_A1109965.jpg` with the pattern
`$$FRAMENR$$_$$SONY_FILENAME$$`. N.I.N.A. still applies the output extension.

Use the Windows installer with the optional Sony ISO plugin selected. The
plugin ZIP is also available for systems with driver 6.4.0.48 and native
companion 1.0.1.23 already installed.

## Windows diagnostic build 6.4.0.47 and Sony ISO plugin 1.1.0

The driver setup dialog belongs to the calling application's window and opens
centred over it. This also applies when N.I.N.A. opens setup on a worker thread
or requests configuration during connection. Setup activates when shown and
does not stay above unrelated applications. No N.I.N.A. modification is required.

### RAW and JPEG Preview

For slower computers, start with **Options → Imaging → Image Options → Advanced
settings → Star sensitivity = Normal**. In the Astro Laptop 3 test, a one-second
full-resolution JPEG with HFR took 85.94 seconds at High sensitivity and 10.64
seconds at Normal. With HFR off it took 7.10 seconds. The High run spent about
79 seconds preparing/analyzing the image; writing the JPEG took 0.01 seconds.
Normal analyzes a smaller image and may detect fewer faint stars. Validate star
detection on actual sky images before using it for focusing. These timings do
not establish that the historical intermittent download/crash issue is fixed.

N.I.N.A. can use JPEG or HEIF snapshots alongside RAW science frames. Select
**JPEG / HEIF - Test frames (Full size, Mono)** for snapshots and
**RAW - Science frames** for normal images in N.I.N.A.'s camera settings.
The driver's **App Settings → Default Capture Format** sets the initial mode.
N.I.N.A.'s per-capture readout selection takes precedence.

Leave the camera in **RAW** and set the camera's JPEG or HEIF size to **L**.
The driver uses the compressed format the camera offers for preview, verifies
it before exposure, and restores the previous format after download. RAW
readout selects RAW before exposing. Format restoration also runs on handled
errors and disconnect. A process crash or unplugged camera can prevent
restoration; check the camera's format after either event. HEIF preview decoding
requires Windows HEIF Image Extensions and HEVC Video Extensions. The driver
requests original-size transfers for RAW and previews when the camera reports
2M and then restores the camera setting.

JPEG is decoded to monochrome pixels without a Bayer mosaic. Its 8-bit source
values are scaled into the RAW numeric range (0..16383 for the tested A1).
This preserves a shared RAW bit-depth setting in N.I.N.A.; it does not add precision.
The driver reports the full active image dimensions and original physical pixel
size. On the tested A1 this is 8640x5760 at 4.15 micrometres. JPEG dimensions must
match the camera's reported active/cropped dimensions; smaller JPEGs are rejected
with an explicit error rather than silently reporting the wrong pixel scale.
Plate solving itself has not yet been validated. JPEG Preview is processed,
lossy camera data for preview/targeting, not linear RAW for calibration/stacking.
N.I.N.A.'s ASCOM adapter takes bit depth from its camera profile. Keep the RAW
bit depth there (14 on this A1). JPEG source precision remains 8 bits.

RAW science readout returns the unprocessed Bayer array. BULB requires a compatible shutter mode; electronic
shutter cannot provide BULB on A1. The driver checks BULB readback before
starting capture instead of silently accepting the camera's 30-second setting.

The JPEG decoder avoids the native RGB expansion and a redundant full-frame
bitmap copy. Direct ASCOM tests with A1 JPEG Light, full size and 2-second
exposure and automatic RAW/JPEG switching completed 3/3 JPEG frames in
3.77-3.86 seconds and 3/3 RAW frames in 6.09-6.10 seconds. All six restored RAW.
An additional x86 JPEG/RAW pair passed. Tests through the installed N.I.N.A.
ASCOM adapter and ISO plugin captured JPEG at ISO 3200 in 4.29 seconds and RAW
at ISO 2500 in 6.79 seconds, with actual ISO readback. Timing includes exposure,
download, decoding and array retrieval; it excludes N.I.N.A.'s complete UI
processing/saving pipeline. The original intermittent RAW failure remains unproven.

### ISO numbers in the sequencer

The standard N.I.N.A. ASCOM adapter discards the gain labels and displays indexes.
The **Sony ISO** plugin adds **Sony Mirrorless (ISO)** to the camera chooser.
With that entry, Gain fields contain actual ISO numbers: select **2500**, not
index **18**. **0 means AUTO**. Supported values come from the camera's driver.
Update old sequence/template gain values before using this entry.

Run `build-nina-plugin.ps1` to build, test and package the plugin, or add
`-Install` while N.I.N.A. is closed. See [plugin instructions](NinaSonyIso/README.md).
Tested against N.I.N.A. 3.2.0.9001. The application loaded the plugin successfully.
The user confirmed the ISO selectors work after the 1.0.1 provider/UI fix.

### Compact JPEG snapshot files

With Sony ISO plugin 1.1.0, JPEG SNAPSHOT captures save as the original `.jpg`
when Imaging's Save switch is on. The plugin keeps the configured snapshot path
and filename pattern. A physical A1 8640x5760 snapshot saved 1,298,268 bytes.
RAW images use normal FITS/XISF saving; the global format is unchanged. The
driver's new `Sony.GetLastJpeg` ASCOM action returns the last completed JPEG.
The saved JPEG is original camera data, including color/EXIF, and does not have
N.I.N.A. FITS metadata or display stretch. See the plugin README for save-event
metadata details. Existing FITS files are not converted or deleted.

### Build and verification

Run `powershell -NoProfile -ExecutionPolicy Bypass -File .\build-windows.ps1`.
The script downloads pinned Microsoft Roslyn 4.14.0 and .NET Framework 4.0
reference assemblies 1.0.3 from NuGet into the local app data build cache.
ASCOM Platform must already be installed. The target is full .NET Framework 4.0:
the installed ASCOM utilities require System.Web.Extensions, which Client Profile
does not provide. COM registration is disabled during builds.

This release uses native **SonyMTPCamera 1.0.1.32** from
`build-native-windows.ps1`. It applies [the native patch](native/automatic-format.patch)
to pinned upstream commit `21f469f6d2e9516ec4896eaa0ec9c45c4e96d92d`.
The patch negotiates Sony protocol 300, bounds-checks/skips newer property types,
handles absent properties, and uses direct ISO/shutter writes when advertised.
The managed driver verifies ISO and automatic shutter speed before exposing. The native build needs
Visual Studio 2022 C++ Build Tools and Windows SDK 10.0.22621.0. It preserves the
installed LibRaw/turbojpeg binaries and checks the x86 LibRaw import source hash.
Native upstream C4251/C4267 and pointer conversion warnings remain visible in
build output; this is a diagnostic build, not a warning-free native release.

The companion preserves the **SonyMTPCamera 1.0.1.21** ABI.
Its ImageInfo includes metadata size and pointer fields. It does not call the
obsolete RefreshPropertyList export. The older native DLL from the upstream
master branch has a different ImageInfo layout and must not be mixed with this
build. Build scripts stage output and do not install it into Windows.
Reference: upstream [workerThread native header](https://github.com/dougforpres/SonyCamera/blob/21f469f6d2e9516ec4896eaa0ec9c45c4e96d92d/SonyMTPCamera/SonyMTPCamera.h).

Run `verify-native-abi.ps1` with both 32-bit and 64-bit Windows PowerShell to
check exports and structure size. Run `verify-image-conversion.ps1` with Windows
PowerShell to check RAW conversion, buffer isolation, and malformed image rejection.
Neither check opens a camera.

Always-on capture logs are written to `%LOCALAPPDATA%\ASCOM\SonyMirrorless\Logs`.
Each session keeps a current segment and one previous segment, each about 10 MiB.
There is no automatic cleanup of old sessions yet.

The historical Inno Setup script still contains the original developer's paths
and versions. The current update installer is built with `build-installer.ps1`
and `installer/SonyMirrorless.iss`. For this release, run `build-windows.ps1`,
`build-native-windows.ps1` and `build-nina-plugin.ps1` first. Output is in
`build/SonyMirrorless-7.0.0.5`.
It updates an existing Sony driver, optionally installs Sony ISO for the current
Windows user, verifies payload hashes, and backs up driver files and ASCOM
settings under `%PROGRAMDATA%\ASCOM\SonyMirrorless\InstallHistory`. It checks
COM activation, native exports and strong-name signatures in x86/x64. A backup
folder's `ROLLBACK-AS-ADMIN.cmd` restores the previous driver with N.I.N.A. closed.
It preserves existing camera/USB configuration. The original Sony driver and
ASCOM Platform are prerequisites; it is not a replacement for USB-device setup.

Before replacing the managed DLL, close all ASCOM camera clients, back up the
installed managed/native files and both COM registry views, and preserve the
existing native dependencies. Register the signed managed DLL with .NET 4
RegAsm `/codebase` in both architectures. Verify the installed SHA-256 afterward.

More info to come.  For now, see https://retro.kiwi/

## Dependencies
https://github.com/dougforpres/SonyCamera
A Windows DLL that communicates with compatible Sony cameras via USB
(see the [ChangeLog file](https://github.com/dougforpres/SonyCamera/blob/master/ChangeLog.md) in that repo for a list of major improvements.  This project only serves as an ASCOM front-end for that DLL)

## Wiki
This project has a [Wiki](https://github.com/dougforpres/ASCOMSonyCameraDriver/wiki) with a bunch of information covering:
* How to download the installer
* How to enable logging (if needed)
* Supported Cameras
* Some hints and tips

## Reporting Issues
Please do not use the GitHub "Issue" feature to report a problem (update - I've disabled it).  This is because GitHub's system refuses to email me when you create or update an issue.  It can take weeks or months for me to notice, and by then you've got upset with me not responding and are off telling your mates that I'm not being helpful.
Check out the Wiki (described above).  There is a page on Troubleshooting and Reporting a problem, along with a contact email address.
