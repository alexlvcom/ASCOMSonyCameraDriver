param([string]$NativeDirectory = (Join-Path $env:LOCALAPPDATA 'SonyDriverBuild\NativeFastUsb'))
$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'build\SonyMirrorless-7.0.0.3'
$package = Join-Path $output 'package'
$payload = Join-Path $package 'payload'
$native = $NativeDirectory
foreach ($folder in @('managed','x64','x86','plugin','runtime','licenses')) { New-Item -ItemType Directory -Force (Join-Path $payload $folder) | Out-Null }
Copy-Item "$PSScriptRoot\ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.dll","$PSScriptRoot\ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.pdb" "$payload\managed" -Force
foreach ($arch in @('x64','x86')) {
    $nativeVersion = (Get-Item (Join-Path $native "$arch\SonyMTPCamera.dll")).VersionInfo.FileVersion.Trim([char]0)
    if ($nativeVersion -ne '1.0.1.32') { throw "Build native companion 1.0.1.32 before packaging $arch." }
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
Sony Mirrorless 7.0.0.3 / Sony ISO plugin 1.3.1

Close N.I.N.A. and other ASCOM camera clients before setup.
Requires Windows x64, ASCOM Platform 6.4+, the original Sony Mirrorless driver,
and a Sony USB connection in PC Remote or Remote Shooting mode.
Tested with ASCOM 7.1 and N.I.N.A. 3.2.0.9001.
Sony ISO adds $$SONY_ISO$$, $$SONY_FILENAME$$ and $$SONY_FSTOP$$ to N.I.N.A. file patterns.
Sony capture metadata is also included in FITS headers under the SONY prefix.

Setup installs the managed driver, x86/x64 SonyMTPCamera 1.0.1.32 and the exact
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
Select JPEG / HEIF - Test frames for snapshots and RAW - Science frames for sequences.
Imaging Save ON writes original camera .jpg or .HIF snapshots. RAW saves as FITS.
Keep the camera's JPEG or HEIF size L. HEIF needs the Windows HEIF and HEVC extensions.
Setup lists the cameras from its most recent scan. Use Refresh after swapping cameras.
Use Sony Mirrorless Setup > Lens Focus to choose the lens profile. Set the lens
switch to AF and the camera to MF. For a near-infinity profile, pre-focus on a
star, then connect the Sony camera before connecting Sony Lens Focuser in N.I.N.A.
Indoor USB focus movement was verified. Star-field autofocus still needs testing.
The installer preserves the current Windows USB driver. The optional libusbK
transport uses the separate Sony USB driver from Camera Remote SDK 2.02.
Native code can also use the Microsoft WPD driver.
'@ | Set-Content "$package\INSTALL.txt" -Encoding UTF8
Get-ChildItem $payload -File -Recurse | Where-Object {$_.FullName -ne "$payload\manifest.json"} | ForEach-Object { [pscustomobject]@{Path=$_.FullName.Substring($payload.Length+1);SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash} } | ConvertTo-Json | Set-Content "$payload\manifest.json"
$iscc = Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'
if (!(Test-Path $iscc)) { throw 'Inno Setup 6 compiler is required.' }
& $iscc "/DPackageDir=$package" "/DOutputDir=$output" "$PSScriptRoot\installer\SonyMirrorless.iss"
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
Copy-Item "$PSScriptRoot\artifacts\SonyISO-1.3.1-NINA3.2.zip" $output -Force
Copy-Item "$package\INSTALL.txt" $output -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$nativeSourceAsset = 'SonyMTPCamera-1.0.1.32-Source.zip'
$archivePath = Join-Path $output $nativeSourceAsset
$temporaryArchive = Join-Path $output ([Guid]::NewGuid().ToString('N') + '.zip')
$commit = git -C $PSScriptRoot rev-parse HEAD
if ($LASTEXITCODE) { throw 'Could not identify the release commit.' }
$archive = [IO.Compression.ZipFile]::Open($temporaryArchive, [IO.Compression.ZipArchiveMode]::Create)
try {
    $sourceExtensions = @('.c', '.cpp', '.cs', '.def', '.filters', '.h', '.hpp', '.md', '.rc', '.sln', '.txt', '.vcxproj', '.xml')
    foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File) {
        if ($file.Name -ne 'LICENSE' -and $file.Extension -notin $sourceExtensions) { continue }
        $relative = $file.FullName.Substring($source.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, "SonyMTPCamera-source/$relative")
    }
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot 'build-native-windows.ps1'), 'Build-recipe/build-native-windows.ps1')
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'native') -File) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, ('Build-recipe/native/' + $file.Name))
    }
    $writer = [IO.StreamWriter]::new($archive.CreateEntry('SOURCE.txt').Open())
    try {
        $writer.WriteLine('SonyMTPCamera 1.0.1.32 corresponding source and build recipe.')
        $writer.WriteLine("Driver release commit $commit in github.com/alexlvcom/ASCOMSonyCameraDriver.")
        $writer.WriteLine('The source tree has the accompanying patches applied. The build recipe fetches the pinned upstream tree and applies them.')
    } finally { $writer.Dispose() }
} finally { $archive.Dispose() }
Move-Item -LiteralPath $temporaryArchive -Destination $archivePath -Force
& { foreach ($asset in @('SonyMirrorless-7.0.0.3-Setup.exe', 'SonyISO-1.3.1-NINA3.2.zip', $nativeSourceAsset, 'INSTALL.txt')) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $output $asset)).Hash
    "$hash  $asset"
} } | Set-Content "$output\SHA256SUMS.txt"
"Installer, plugin and native source: $output"
