$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'build\SonyMirrorless-7.0.0.0'
$package = Join-Path $output 'package'
$payload = Join-Path $package 'payload'
$native = Join-Path $env:LOCALAPPDATA 'SonyDriverBuild\NativeFastUsb'
foreach ($folder in @('managed','x64','x86','plugin','runtime','licenses')) { New-Item -ItemType Directory -Force (Join-Path $payload $folder) | Out-Null }
Copy-Item "$PSScriptRoot\ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.dll","$PSScriptRoot\ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.pdb" "$payload\managed" -Force
foreach ($arch in @('x64','x86')) {
    foreach ($name in @('SonyMTPCamera.dll','libraw.dll','turbojpeg.dll')) { Copy-Item "$native\$arch\$name" "$payload\$arch" -Force }
    $redist = Join-Path $env:LOCALAPPDATA "SonyDriverBuild\Redistributables\vc_redist.$arch.exe"
    $signature = Get-AuthenticodeSignature -LiteralPath $redist
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw 'Invalid Microsoft runtime signature.' }
    Copy-Item $redist "$payload\runtime" -Force
}
Copy-Item "$PSScriptRoot\NinaSonyIso\bin\Release\net8.0-windows\NINA.Plugin.SonyISO.dll","$PSScriptRoot\NinaSonyIso\README.md" "$payload\plugin" -Force
Copy-Item "$PSScriptRoot\installer\Install-Driver.ps1" $package -Force
Copy-Item "$PSScriptRoot\installer\Verify-Installed.ps1" $payload -Force
Copy-Item "$PSScriptRoot\ASCOMSonyCameraDriver\License Info.txt" "$payload\licenses" -Force
$source = Get-Content "$native\source-path.txt"
Copy-Item "$source\LICENSE" "$payload\licenses\SonyCamera-GPL3.txt" -Force
@'
Sony Mirrorless 7.0.0.0 / Sony ISO plugin 1.3.0

Close N.I.N.A. and other ASCOM camera clients before setup.
Requires Windows x64, ASCOM Platform 6.4+, the original Sony Mirrorless driver,
and an already configured Sony USB
connection. Tested with ASCOM 7.1 and N.I.N.A. 3.2.0.9001.
Sony ISO adds $$SONY_ISO$$, $$SONY_FILENAME$$ and $$SONY_FSTOP$$ to N.I.N.A. file patterns.
Sony capture metadata is also included in FITS headers under the SONY prefix.

Setup installs the managed driver, x86/x64 SonyMTPCamera 1.0.1.30 and the exact
LibRaw/turbojpeg dependencies used on the tested PC. Microsoft-signed Visual C++
runtime installers are included and run only if needed.
Existing driver files and ASCOM settings are backed up before replacement.
Rollback: open C:\ProgramData\ASCOM\SonyMirrorless\InstallHistory and run the
backup folder's ROLLBACK-AS-ADMIN.cmd as administrator with N.I.N.A. closed.
Shared Microsoft runtime updates are not rolled back.

Select the optional plugin task for the Windows account that runs N.I.N.A.
Alternatively extract the separate SonyISO ZIP into:
%LOCALAPPDATA%\NINA\Plugins\3.0.0\
The resulting path must be Sony ISO\NINA.Plugin.SonyISO.dll.

In N.I.N.A. select Sony Mirrorless Camera. Gain values are ISO numbers:
old gain 18 -> ISO 2500; 0 -> AUTO. Update old sequences/templates manually.
Select JPEG - Test frames for snapshots and RAW - Science frames for sequences.
Imaging Save ON writes original camera JPEG for JPEG snapshots. RAW saves as FITS.
Keep the camera's JPEG size L. This preserves full resolution for plate solving.
Original intermittent download/crash behavior is NOT proven fixed.
Setup now opens as an owned dialog above the calling application.
Fast USB connection needs the Sony USB driver from Camera Remote SDK 2.02.
With Microsoft WPD selected, the existing connection path remains available.
The Sony USB driver is not installed by this setup.
'@ | Set-Content "$package\INSTALL.txt" -Encoding UTF8
Get-ChildItem $payload -File -Recurse | Where-Object {$_.FullName -ne "$payload\manifest.json"} | ForEach-Object { [pscustomobject]@{Path=$_.FullName.Substring($payload.Length+1);SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash} } | ConvertTo-Json | Set-Content "$payload\manifest.json"
$iscc = Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'
if (!(Test-Path $iscc)) { throw 'Inno Setup 6 compiler is required.' }
& $iscc "/DPackageDir=$package" "/DOutputDir=$output" "$PSScriptRoot\installer\SonyMirrorless.iss"
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
Copy-Item "$PSScriptRoot\artifacts\SonyISO-1.3.0-NINA3.2.zip" $output -Force
Copy-Item "$package\INSTALL.txt" $output -Force
& { foreach ($asset in @('SonyMirrorless-7.0.0.0-Setup.exe', 'SonyISO-1.3.0-NINA3.2.zip', 'INSTALL.txt')) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $output $asset)).Hash
    "$hash  $asset"
} } | Set-Content "$output\SHA256SUMS.txt"
"Installer and plugin: $output"
