# Sony USB connection performance

The first Sony A1 connection through Microsoft WPD took about 31 seconds.
Windows reported a timeout on MTP GetStorageIDs (`0x1004`). Removing that
request prevented Sony initialization on the test camera.

Version 6.4.0.51 supports an optional faster USB route through libusbK.
The Sony A1 (ILCE-1) connected **654 ms** after Windows rediscovered it
following a camera power cycle and USB reconnect. A subsequent reconnect
with the camera already present took **505 ms**. The first measurement
starts when Windows reports the device, so it excludes USB enumeration time.
RAW capture and metadata transfer were verified with the ILCE-1 on libusbK.

## USB driver selection

In 7.0.0.1 and later, 64-bit clients read the camera model from Windows and
use the same camera profiles as Microsoft WPD. Windows driver binding determines
which route is used. Install the Sony USB driver
from the Windows Camera Remote SDK package separately.
The original Sony ASCOM driver and ASCOM Platform are prerequisites for the
update installer. Microsoft WPD remains available for regular MTP access
and for applications that need it.

To switch back, close camera clients, open **Device Manager**, find the
**Sony Remote Control Camera**, and remove its Sony USB driver. Reconnect
the camera or scan for hardware changes. Verify that Windows selected the
Microsoft **MTP USB Device** driver. Before removing a driver package with
PnPUtil, confirm its current published INF name in Device Manager. Windows
assigns that name during installation.

## Native source

The SonyMTPCamera companion is based on [upstream commit
21f469f](https://github.com/dougforpres/SonyCamera/tree/21f469f6d2e9516ec4896eaa0ec9c45c4e96d92d).
The release includes its patched source. This repository holds the build
script, patches and libusbK import definitions. The installer uses the Sony
USB driver installed on the system. The Camera Remote SDK package is
available from [Sony](https://support.d-imaging.sony.co.jp/app/sdk/en/).
