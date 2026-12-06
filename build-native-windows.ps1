# Build the native companion without replacing installed camera dependencies.
param([string]$OutputRoot = (Join-Path $env:LOCALAPPDATA 'SonyDriverBuild\NativeFastUsb'))
$ErrorActionPreference = 'Stop'
$commit = '21f469f6d2e9516ec4896eaa0ec9c45c4e96d92d'
$archiveHash = 'C400466D65AFD6327DDD37FA3F873907E0518B7C437FC0DA3DFBC019AA0FBD5E'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual Studio 2022 C++ Build Tools and Windows SDK 10.0.22621.0 are required.' }
$msbuild = Join-Path $vs 'MSBuild\Current\Bin\MSBuild.exe'
$vcVersion = (Get-Content (Join-Path $vs 'VC\Auxiliary\Build\Microsoft.VCToolsVersion.default.txt')).Trim()
$vc = Join-Path $vs "VC\Tools\MSVC\$vcVersion\bin\Hostx64\x86"
New-Item -ItemType Directory -Force $OutputRoot | Out-Null
$zip = Join-Path $OutputRoot 'upstream.zip'
if (!(Test-Path $zip)) { Invoke-WebRequest "https://api.github.com/repos/dougforpres/SonyCamera/zipball/$commit" -UseBasicParsing -OutFile $zip }
if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $archiveHash) { throw 'Native source archive hash mismatch.' }
# A fresh directory lets git apply fail closed rather than accepting a stale patch.
$source = Join-Path $OutputRoot ('source-' + [Guid]::NewGuid().ToString('N'))
Expand-Archive $zip $source
$root = (Get-ChildItem $source -Directory | Select-Object -First 1).FullName
Push-Location $root
try {
    & git apply --check (Join-Path $PSScriptRoot 'native\automatic-format.patch')
    if ($LASTEXITCODE) { throw 'Native patch check failed.' }
    & git apply (Join-Path $PSScriptRoot 'native\automatic-format.patch')
    if ($LASTEXITCODE) { throw 'Native patch failed.' }
    & git apply (Join-Path $PSScriptRoot 'native\original-filename.patch')
    if ($LASTEXITCODE) { throw 'Native filename patch failed.' }
    & git apply --check (Join-Path $PSScriptRoot 'native\fast-libusbk.patch')
    if ($LASTEXITCODE) { throw 'Fast USB patch check failed.' }
    & git apply (Join-Path $PSScriptRoot 'native\fast-libusbk.patch')
    if ($LASTEXITCODE) { throw 'Fast USB patch failed.' }
    & git apply (Join-Path $PSScriptRoot 'native\heif-preview.patch')
    if ($LASTEXITCODE) { throw 'HEIF preview patch failed.' }
    & git apply (Join-Path $PSScriptRoot 'native\lens-focus.patch')
    if ($LASTEXITCODE) { throw 'Native lens focus patch failed.' }
    $rc = Join-Path $root 'SonyMTPCamera\Version.rc'
    $text = [IO.File]::ReadAllText($rc).Replace('1,0,1,21','1,0,1,32').Replace('1.0.1.21','1.0.1.32')
    [IO.File]::WriteAllText($rc,$text,[Text.Encoding]::Unicode)
    $usbLib = Join-Path $root 'SonyMTPCamera\libUSBK'
    $usbDef = Join-Path $PSScriptRoot 'native\libusbK-x64.def'
    $vc64 = $vc.Replace('Hostx64\x86','Hostx64\x64')
    & "$vc64\lib.exe" /nologo /machine:x64 "/def:$usbDef" "/out:$usbLib\libusbK-x64.lib"
    if ($LASTEXITCODE) { throw 'libusbK import library generation failed.' }
    # Upstream omits the current x86 LibRaw import library. Generate it from the
    # pinned upstream DLL. Require a byte-for-byte match with this PC's dependency.
    $raw = Join-Path $root 'SonyMTPCamera\libraw'
    if ((Get-FileHash "$raw\libraw.dll").Hash -ne (Get-FileHash "$env:WINDIR\SysWOW64\libraw.dll").Hash) { throw 'Installed x86 LibRaw differs from pinned native source.' }
    $exports = & "$vc\dumpbin.exe" /exports "$raw\libraw.dll"
    $names = @($exports | ForEach-Object { if ($_ -match '^\s+\d+\s+[0-9A-F]+\s+[0-9A-F]+\s+(\S+)') { $Matches[1] } })
    if ($names.Count -lt 10) { throw 'Could not inspect LibRaw exports.' }
    @('LIBRARY libraw.dll','EXPORTS') + $names | Set-Content "$raw\libraw.def" -Encoding ASCII
    & "$vc\lib.exe" /nologo /machine:x86 "/def:$raw\libraw.def" "/out:$raw\libraw.lib"
    if ($LASTEXITCODE) { throw 'LibRaw import library generation failed.' }
    foreach ($arch in @('x64','x86')) {
        $platform = if ($arch -eq 'x86') { 'Win32' } else { 'x64' }
        $out = Join-Path $OutputRoot $arch
        $int = Join-Path $OutputRoot "obj-$arch"
        & $msbuild "$root\SonyMTPCamera\SonyMTPCamera.vcxproj" /t:Rebuild /p:Configuration=Release "/p:Platform=$platform" /p:LanguageStandard=stdcpp20 /p:WindowsTargetPlatformVersion=10.0.22621.0 "/p:OutDir=$out\" "/p:IntDir=$int\" /v:minimal /nologo
        if ($LASTEXITCODE) { throw "Native $arch build failed." }
        $system = if ($arch -eq 'x86') { "$env:WINDIR\SysWOW64" } else { "$env:WINDIR\System32" }
        Copy-Item "$system\libraw.dll","$system\turbojpeg.dll" $out -Force
        Get-FileHash "$out\SonyMTPCamera.dll"
    }
    $root | Set-Content (Join-Path $OutputRoot 'source-path.txt')
} finally { Pop-Location }
