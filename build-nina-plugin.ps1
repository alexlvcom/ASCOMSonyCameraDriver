param([switch]$Install)
$ErrorActionPreference = 'Stop'
& dotnet build "$PSScriptRoot\NinaSonyIso.Tests\NinaSonyIso.Tests.csproj" -c Release --nologo
if ($LASTEXITCODE) { throw 'Plugin build failed.' }
& dotnet "$PSScriptRoot\NinaSonyIso.Tests\bin\Release\net8.0-windows\NinaSonyIso.Tests.dll"
if ($LASTEXITCODE) { throw 'Plugin tests failed.' }
$artifacts = Join-Path $PSScriptRoot 'artifacts'
$stage = Join-Path $artifacts 'Sony ISO'
New-Item -ItemType Directory -Force $stage | Out-Null
$dll = Join-Path $PSScriptRoot 'NinaSonyIso\bin\Release\net8.0-windows\NINA.Plugin.SonyISO.dll'
Copy-Item $dll $stage -Force
Copy-Item "$PSScriptRoot\NinaSonyIso\README.md" $stage -Force
$zip = Join-Path $artifacts 'SonyISO-1.3.1-NINA3.2.zip'
Compress-Archive -LiteralPath $stage -DestinationPath $zip -Force
Get-FileHash $zip
if ($Install) {
    if (Get-Process NINA -ErrorAction SilentlyContinue) { throw 'Close NINA before installing the plugin.' }
    $nina = Join-Path $env:ProgramFiles "N.I.N.A. - Nighttime Imaging 'N' Astronomy"
    $assembly = [Reflection.Assembly]::LoadFrom("$nina\NINA.Plugin.dll")
    $folder = $assembly.GetType('NINA.Plugin.Constants').GetField('UserExtensionsFolder').GetValue($null)
    if (!$folder) { throw 'NINA plugin folder could not be resolved.' }
    $dest = Join-Path $folder 'Sony ISO'
    New-Item -ItemType Directory -Force $dest | Out-Null
    foreach ($file in Get-ChildItem -LiteralPath $stage -File) {
        Copy-Item -LiteralPath $file.FullName -Destination $dest -Force
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash (Join-Path $dest $file.Name)).Hash) { throw 'Installed plugin hash mismatch.' }
    }
    "Installed Sony ISO into $dest"
}
