param(
    [string]$PackageRoot = (Join-Path $PSScriptRoot 'payload'),
    [switch]$InstallPlugin,
    [switch]$CheckOnly,
    [string]$RestoreBackup
)
$ErrorActionPreference = 'Stop'
$history = Join-Path $env:ProgramData 'ASCOM\SonyMirrorless\InstallHistory'
New-Item -ItemType Directory -Force $history | Out-Null
$log = Join-Path $history 'latest-install.log'
$errorFile = Join-Path $history 'latest-error.txt'
'' | Set-Content -LiteralPath $errorFile
Start-Transcript -Path $log -Force | Out-Null
function Invoke-RegAsm([string]$dll, [switch]$Unregister) {
    $operation = if ($Unregister) { '/unregister' } else { '/codebase' }
    foreach ($arch in @('Framework','Framework64')) {
        & "$env:WINDIR\Microsoft.NET\$arch\v4.0.30319\RegAsm.exe" $dll $operation /nologo
        if ($LASTEXITCODE) { throw "ASCOM COM registration failed: $arch" }
    }
}
function Restore-Files($manifest) {
    foreach ($file in $manifest) {
        if ($file.Existed) { Copy-Item -LiteralPath $file.Backup -Destination $file.Destination -Force }
        elseif (Test-Path -LiteralPath $file.Destination) { Remove-Item -LiteralPath $file.Destination -Force }
    }
}
try {
    if (![Environment]::Is64BitOperatingSystem -or ![Environment]::Is64BitProcess) { throw 'Use this installer on Windows x64.' }
    if (Get-Process NINA -ErrorAction SilentlyContinue) { throw 'Close N.I.N.A. before installation or rollback. No camera client may be running.' }
    $identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (!$identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run setup as administrator.' }
    $dest = Join-Path $env:CommonProgramW6432 'ASCOM\Camera'
    $driver = Join-Path $dest 'ASCOM.SonyMirrorless.Camera.dll'
    $profileKey = 'HKLM\SOFTWARE\WOW6432Node\ASCOM\Camera Drivers\ASCOM.SonyMirrorless.Camera'
    $focusProfileKey = 'HKLM\SOFTWARE\WOW6432Node\ASCOM\Focuser Drivers\ASCOM.SonyMirrorless.Focuser'
    if ($RestoreBackup) {
        $manifest = Get-Content "$RestoreBackup\files.json" -Raw | ConvertFrom-Json
        if ((Test-Path $driver) -and [Reflection.AssemblyName]::GetAssemblyName($driver).Version -ge [version]'7.0.0.2') {
            Invoke-RegAsm $driver -Unregister
        }
        Restore-Files $manifest
        if (Test-Path $driver) { Invoke-RegAsm $driver }
        if (Test-Path "$RestoreBackup\profile.reg") { & reg.exe import "$RestoreBackup\profile.reg"; if ($LASTEXITCODE) { throw 'Profile rollback failed.' } }
        if (Test-Path "$RestoreBackup\focus-profile.reg") { & reg.exe import "$RestoreBackup\focus-profile.reg"; if ($LASTEXITCODE) { throw 'Focuser profile rollback failed.' } }
        'Rollback complete. Existing capture files and NINA profiles were not changed.'
        exit 0
    }
    if (!(Test-Path -LiteralPath $driver)) { throw 'Install the original Sony Mirrorless driver and configure the Sony USB connection before applying this diagnostic update.' }
    $platform = Get-ItemPropertyValue 'HKLM:\SOFTWARE\WOW6432Node\ASCOM' -Name PlatformVersion -ErrorAction SilentlyContinue
    if (!$platform -or [version]$platform -lt [version]'6.4') { throw 'Install ASCOM Platform 6.4 or later first. This build was tested with Platform 7.1.' }
    $files = Get-Content (Join-Path $PackageRoot 'manifest.json') -Raw | ConvertFrom-Json
    foreach ($file in $files) {
        if ($file.Path -isnot [string]) { throw 'Invalid package manifest path.' }
        $source = Join-Path $PackageRoot $file.Path
        if (!(Test-Path -LiteralPath $source) -or (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $file.SHA256) { throw "Package hash mismatch: $($file.Path)" }
    }
    if ($InstallPlugin) {
        $ninaCore="${env:ProgramFiles}\N.I.N.A. - Nighttime Imaging 'N' Astronomy\NINA.Core.dll"
        if (!(Test-Path $ninaCore) -or [Reflection.AssemblyName]::GetAssemblyName($ninaCore).Version -lt [version]'3.2.0.9001') { throw 'N.I.N.A. 3.2.0.9001 or later must be installed before selecting the Sony ISO plugin.' }
    }
    if ($CheckOnly) { 'Package and prerequisites checked.'; exit 0 }
    $backup = Join-Path $history ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
    New-Item -ItemType Directory -Force $backup | Out-Null
    $backup | Set-Content (Join-Path $history 'latest-backup.txt')
    $entries = New-Object Collections.Generic.List[object]
    function Add-File([string]$relative, [string]$destination) {
        $entry = [pscustomobject]@{Source=(Join-Path $PackageRoot $relative); Destination=$destination; Existed=(Test-Path -LiteralPath $destination); Backup=(Join-Path $backup ($entries.Count.ToString('000')+'-'+[IO.Path]::GetFileName($destination)))}
        $entries.Add($entry)
    }
    Add-File 'managed\ASCOM.SonyMirrorless.Camera.dll' $driver
    Add-File 'managed\ASCOM.SonyMirrorless.Camera.pdb' (Join-Path $dest 'ASCOM.SonyMirrorless.Camera.pdb')
    foreach ($arch in @('x64','x86')) {
        $system = if ($arch -eq 'x64') { "$env:WINDIR\System32" } else { "$env:WINDIR\SysWOW64" }
        foreach ($name in @('SonyMTPCamera.dll','libraw.dll','turbojpeg.dll')) { Add-File "$arch\$name" (Join-Path $system $name) }
    }
    if ($InstallPlugin) {
        $pluginDir = Join-Path $env:LOCALAPPDATA 'NINA\Plugins\3.0.0\Sony ISO'
        Add-File 'plugin\NINA.Plugin.SonyISO.dll' (Join-Path $pluginDir 'NINA.Plugin.SonyISO.dll')
        Add-File 'plugin\README.md' (Join-Path $pluginDir 'README.md')
    }
    foreach ($entry in $entries) { if ($entry.Existed) { Copy-Item -LiteralPath $entry.Destination -Destination $entry.Backup } }
    $entries.ToArray() | ConvertTo-Json | Set-Content (Join-Path $backup 'files.json')
    @(foreach ($entry in $entries) { if ($entry.Existed) { Get-FileHash -LiteralPath $entry.Destination | Select-Object Path,Hash } }) | ConvertTo-Json | Set-Content (Join-Path $backup 'original-hashes.json')
    if (Test-Path 'HKLM:\SOFTWARE\WOW6432Node\ASCOM\Camera Drivers\ASCOM.SonyMirrorless.Camera') {
        & reg.exe export $profileKey "$backup\profile.reg" /y
        if ($LASTEXITCODE) { throw 'Could not back up ASCOM settings.' }
    }
    if (Test-Path $focusProfileKey.Replace('HKLM\','HKLM:\')) {
        & reg.exe export $focusProfileKey "$backup\focus-profile.reg" /y
        if ($LASTEXITCODE) { throw 'Could not back up focuser settings.' }
    }
    foreach ($view in @('HKCU\Software\retro.kiwi\SonyMTPCamera.dll','HKLM\SOFTWARE\Classes\CLSID\{33a95fe9-6775-4291-a16c-d6a2f5e4812c}','HKLM\SOFTWARE\Classes\WOW6432Node\CLSID\{33a95fe9-6775-4291-a16c-d6a2f5e4812c}')) {
        $providerPath=$view.Replace('HKLM\','HKLM:\').Replace('HKCU\','HKCU:\')
        if (Test-Path $providerPath) { & reg.exe export $view (Join-Path $backup ('registry-'+[Guid]::NewGuid().ToString('N')+'.reg')) /y | Out-Null }
    }
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $backup 'Restore-Driver.ps1')
    @('@echo off','powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Restore-Driver.ps1" -RestoreBackup "%~dp0"','pause') | Set-Content (Join-Path $backup 'ROLLBACK-AS-ADMIN.cmd') -Encoding ASCII
    # Redistributables are Microsoft-signed and only run when older than this
    # native build's toolchain. They are shared prerequisites, not rolled back.
    foreach ($arch in @('x64','x86')) {
        $key = "HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\$arch"
        $runtime = Get-ItemProperty $key -ErrorAction SilentlyContinue
        if (!$runtime -or $runtime.Major -lt 14 -or ($runtime.Major -eq 14 -and $runtime.Minor -lt 44)) {
            $redist = Join-Path $PackageRoot "runtime\vc_redist.$arch.exe"
            $signature = Get-AuthenticodeSignature -LiteralPath $redist
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw 'Invalid Microsoft runtime signature.' }
            $process = Start-Process -FilePath $redist -ArgumentList @('/install','/quiet','/norestart') -WindowStyle Hidden -Wait -PassThru
            if ($process.ExitCode -notin @(0,1638,3010)) { throw "Visual C++ runtime installation failed: $($process.ExitCode)" }
        }
    }
    try {
        foreach ($entry in $entries) {
            New-Item -ItemType Directory -Force (Split-Path -Parent $entry.Destination) | Out-Null
            Copy-Item -LiteralPath $entry.Source -Destination $entry.Destination -Force
        }
        Invoke-RegAsm $driver
        if (Test-Path "$backup\profile.reg") { & reg.exe import "$backup\profile.reg"; if ($LASTEXITCODE) { throw 'Could not restore ASCOM settings.' } }
        if (Test-Path "$backup\focus-profile.reg") { & reg.exe import "$backup\focus-profile.reg"; if ($LASTEXITCODE) { throw 'Could not restore focuser settings.' } }
        foreach ($entry in $entries) { if ((Get-FileHash -LiteralPath $entry.Source).Hash -ne (Get-FileHash -LiteralPath $entry.Destination).Hash) { throw "Installed file hash mismatch: $($entry.Destination)" } }
        foreach ($system in @('System32','SysWOW64')) {
            & "$env:WINDIR\$system\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PackageRoot 'Verify-Installed.ps1')
            if ($LASTEXITCODE) { throw "COM/native verification failed: $system" }
        }
    } catch {
        $failure = $_
        if ((Test-Path $driver) -and [Reflection.AssemblyName]::GetAssemblyName($driver).Version -ge [version]'7.0.0.2') {
            try { Invoke-RegAsm $driver -Unregister }
            catch { Write-Warning $_ }
        }
        Restore-Files $entries
        if (Test-Path $driver) { Invoke-RegAsm $driver }
        if (Test-Path "$backup\profile.reg") { & reg.exe import "$backup\profile.reg" | Out-Null }
        if (Test-Path "$backup\focus-profile.reg") { & reg.exe import "$backup\focus-profile.reg" | Out-Null }
        throw $failure
    }
    [pscustomobject]@{Computer=$env:COMPUTERNAME;Version=[Reflection.AssemblyName]::GetAssemblyName($driver).Version.ToString();PluginInstalled=[bool]$InstallPlugin;Backup=$backup;Finished=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content (Join-Path $backup 'result.json')
    "SUCCESS. Backup and rollback: $backup"
    "SUCCESS. Driver 7.0.0.5. Sony ISO plugin selected: $InstallPlugin"
    exit 0
} catch {
    ($_.Exception.Message + [Environment]::NewLine + $_.InvocationInfo.PositionMessage) | Set-Content -LiteralPath $errorFile -Encoding UTF8
    Write-Output ($_ | Out-String)
    exit 1
} finally { Stop-Transcript | Out-Null }
