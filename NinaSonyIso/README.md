# Sony ISO for N.I.N.A.

This plugin adds **Sony Mirrorless Camera** to N.I.N.A.'s camera list. The Gain
dropdowns in Imaging and the sequencer contain actual ISO numbers. For example,
select **2500** for ISO 2500 instead of ASCOM gain index 18. **0 means ISO AUTO**.
The field's title remains Gain. The plugin reads the supported ISO list from the
connected camera's ASCOM driver. It does not use a hardcoded A1 table.

## Install and select

Tested with the installed N.I.N.A. **3.2.0.9001** on Windows x64. The Sony ASCOM
driver must already be installed. Automatic RAW/JPEG capture needs managed
driver **6.4.0.46** and its native companion **SonyMTPCamera 1.0.1.22**.

1. Close N.I.N.A. Extract the `Sony ISO` folder from the ZIP into
   `%LOCALAPPDATA%\NINA\Plugins\3.0.0\`.
2. Start N.I.N.A. Select **Sony Mirrorless Camera** as the camera and connect.
3. Select the actual ISO number in Gain. For RAW/JPEG select
   **JPEG - Test frames (Full size, Mono)** for snapshots and
   **RAW - Science frames** for normal images in N.I.N.A.'s camera settings.

**Update saved sequences and templates before running them.** With this camera
entry the numbers mean ISO, not old ASCOM indexes. Replace old gain **18** with
**2500**, for example. Unsupported numbers are rejected. A number such as 50
means ISO 50, even if an older sequence used that number with another meaning.
This plugin does not rewrite saved sequences.

The standard Sony ASCOM camera entry remains available with its original gain
indexes. Do not connect both entries at the same time.

JPEG test frames use full active resolution and monochrome luminance. The source
has 8-bit precision scaled into the RAW numeric range. JPEG is processed and
lossy. Science frames use RAW. The driver switches the camera format and restores
its prior format after download. Keep JPEG size L; smaller images are rejected.
Plate solving on a star field has not yet been tested.

## Save test snapshots as JPEG

When the snapshot readout is JPEG, **Save ON** in Imaging saves the original
compressed camera file as `.jpg` in the normal snapshot folder. The image keeps
the configured filename pattern and full active resolution. It is neither
stretched nor recompressed. A full-size A1 test file was 1,298,268 bytes, rather
than a roughly 95 MiB FITS. File size varies with the scene and JPEG quality.
The driver supplies the compressed file using the `Sony.GetLastJpeg` ASCOM action.

N.I.N.A. still receives monochrome pixels for preview, star detection and plate
solving. The saved JPEG retains the camera's original color and EXIF information.
It does not contain N.I.N.A.'s FITS headers. RAW snapshots and normal sequence
frames retain N.I.N.A.'s usual saving behavior. Explicit image exports can still
request the selected scientific file format. The plugin does not change the
global file format, delete older FITS, or create a FITS before saving the JPEG.

The built-in image-save event reports N.I.N.A.'s global file-format enum, even
for this per-image JPEG override. Its actual saved path ends in `.jpg`. Third-party
save-event consumers should use the path extension. The built-in save controller
and image history accepted the JPEG path in the physical test.

To remove the plugin, close N.I.N.A. and move the `Sony ISO` folder outside its
Plugins directory. Select the original Sony ASCOM entry and use gain indexes
again. Removing the plugin does not uninstall the ASCOM driver.

## Build and tests

Run `build-nina-plugin.ps1` from the repository root. It compiles against the
installed N.I.N.A. assemblies and runs ISO mapping and interface dispatch tests.
Only the plugin DLL and this README are packaged. N.I.N.A. supplies its own
assemblies and dependencies. No modified N.I.N.A. executable is needed.

An optional physical camera test is available:

```
dotnet NinaSonyIso.Tests/bin/Release/net8.0-windows/NinaSonyIso.Tests.dll --camera
```

Disconnect all other camera clients first. It uses the installed N.I.N.A. ASCOM
adapter to capture a two-second JPEG at ISO 3200 and RAW at ISO 2500. It leaves
ISO 2500 selected. It does not test the sequencer's visible dropdown or N.I.N.A.'s
complete image-processing/saving pipeline.

Plugin version: 1.3.0. License: MPL-2.0.

1.1.0 adds original JPEG snapshot saving. Driver 6.4.0.46 is required for it.

1.0.1 fixes the MEF equipment-provider export. Version 1.0.0 loaded as a plugin
but did not register its camera entry in the N.I.N.A. chooser.
It also fixes the concrete list type required by N.I.N.A.'s Gain UI converter.

## Original Sony RAW filename

In N.I.N.A., select **Sony Mirrorless Camera** as the camera. Add
`$$SONY_FILENAME$$` under **Options → Imaging → File settings → Image file pattern**.
For example, `$$FRAMENR$$_$$SONY_FILENAME$$` can produce `0001_DSC01234.fits`
from a capture the camera named `DSC01234.ARW`. N.I.N.A. adds its output extension.
Use this alongside your existing pattern to keep the target, date, and frame number.

The filename requires driver 6.4.0.48 and native SonyMTPCamera 1.0.1.23.
The token is empty if the exposure has no Sony filename. It carries the name
only. Your N.I.N.A. output format still controls which file is saved.

## Sony ISO file pattern

Add `$$SONY_ISO$$` to **Options → Imaging → File settings → Image file pattern**.
It uses the same value as `$$GAIN$$` for captures from **Sony Mirrorless Camera**.
For example, `ISO$$SONY_ISO$$` produces `ISO2500` at ISO 2500.

## Sony lens aperture

Add `$$SONY_FSTOP$$` to the same image file pattern to include the aperture.
For example, a lens set to f/2.8 contributes `F2.8`. The token is empty when
the camera does not report a valid f-number, such as with a manual lens.
This requires driver 7.0.0.0 and Sony ISO plugin 1.3.0.

For RAW captures, the plugin also offers:

| Pattern | Value |
| --- | --- |
| `$$SONY_FOCAL_LENGTH$$` | Actual lens focal length, for example `150mm` |
| `$$SONY_RAW_TYPE$$` | `Uncompressed`, `Compressed`, or `LosslessCompressed` |
| `$$SONY_RAW_BITS$$` | Bit depth in the camera's ARW file |
| `$$SONY_SHADING_CORRECTION$$` | Lens shading correction |
| `$$SONY_CA_CORRECTION$$` | Chromatic aberration correction |
| `$$SONY_DISTORTION_CORRECTION$$` | Distortion correction |
| `$$SONY_HISTOGRAM_PEAK_ADU$$` | Most frequent decoded RAW pixel value |
| `$$SONY_HISTOGRAM_PEAK_PCT$$` | That value as a percent of the RAW value range |

The driver reads the first 256 KiB of the captured ARW before releasing its
native image buffer. The plugin uses ExifTool to decode those camera metadata
fields. Install ExifTool at `%LOCALAPPDATA%\Programs\ExifTool\ExifTool.exe` or
put `exiftool.exe` on PATH. Missing fields remain empty. No setting is inferred
from another exposure. The RAW histogram peak is calculated from decoded pixel
data. It is not the camera's JPEG display histogram, so its percent may differ
from the peak shown on the camera screen.

With driver 7.0.0.0 and Sony ISO 1.3.0, `$$CAMERA$$` uses the connected
Sony model. To choose another name, clear **Camera name: Automatic** in
the driver setup, enter the name, and reconnect in N.I.N.A.

## Sony metadata in FITS

Sony captures get `SONY` FITS keywords automatically. To find the fields in a
FITS header viewer, filter by `SONY`. File patterns are optional.

| FITS keyword | Value |
| --- | --- |
| `SONYFILE`, `SONYISO` | Original camera filename and ISO reported in EXIF |
| `SONYFNUM`, `SONYFOCL` | Aperture and actual focal length in mm |
| `SONYRAWT`, `SONYBITS` | RAW compression type and bits per sample |
| `SONYSHAD`, `SONYCHRM`, `SONYDIST` | The three lens correction settings |
| `SONYPKAD`, `SONYPKPC` | RAW histogram peak in ADU and percent |
| `SONYMODL`, `SONYLENS` | Camera and lens model |
| `SONYEXPM`, `SONYWBAL`, `SONYFOCM`, `SONYIBIS` | Exposure, white balance, focus and stabilization settings |
| `SONYLNR`, `SONYHNR`, `SONYLFMW` | Long exposure and high ISO noise reduction, and lens firmware |

The plugin also preserves the EXIF and MakerNotes tags ExifTool can read from
the first 256 KiB of the original ARW. `SONYCNT` gives the number of cards.
Read `SONY0001` through `SONY` plus that four-digit count in order, concatenate
their values, and decode the Base64 as UTF-8 JSON. The JSON preserves original
tag names, groups and long values. The amount of metadata varies by camera,
lens and capture settings. The extra ARW tags require ExifTool.
