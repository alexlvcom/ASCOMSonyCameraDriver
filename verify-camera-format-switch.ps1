# Physical camera test. N.I.N.A. and other camera clients must be disconnected.
param([Parameter(Mandatory=$true)][string]$NativeDirectory, [int]$Cycles = 2)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class NativeFormatTest {
 [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
 public static extern IntPtr LoadLibrary(string path);
}
'@
$module = [NativeFormatTest]::LoadLibrary((Join-Path $NativeDirectory 'SonyMTPCamera.dll'))
if ($module -eq [IntPtr]::Zero) { throw "LoadLibrary failed: $([Runtime.InteropServices.Marshal]::GetLastWin32Error())" }
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.dll'))
$c = [Activator]::CreateInstance($assembly.GetType('ASCOM.SonyMirrorless.Camera'))
$results = @()
try {
    $c.Connected = $true
    if (!$c.Connected) { throw 'Camera not connected' }
    $device = $c.GetType().GetField('camera',[Reflection.BindingFlags]'Static,NonPublic').GetValue($null)
    $handle = $device.GetType().GetField('m_handle',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($device)
    $get = $assembly.GetType('ASCOM.SonyMirrorless.SonyCommon').GetMethod('GetSinglePropertyValue',[Reflection.BindingFlags]'Static,NonPublic')
    function Read-CameraFormat {
        $value = [Activator]::CreateInstance($assembly.GetType('ASCOM.SonyMirrorless.SonyCommon+PropertyValue'))
        $a = [object[]]@($handle,[uint32]0xd253,$value)
        $rc = $get.Invoke($null,$a)
        if ($rc -ne 0) { throw "Read format failed: $rc" }
        return [uint32]$a[2].Value
    }
    $initial = Read-CameraFormat
    if ($initial -ne 1) { throw "Set the camera to RAW before this test. Current format=$initial" }
    "Camera=$($device.DisplayName) initialFormat=$initial managed=$($assembly.GetName().Version) native=$((Get-Item (Join-Path $NativeDirectory 'SonyMTPCamera.dll')).VersionInfo.FileVersion)"
    for ($cycle=1; $cycle -le $Cycles; $cycle++) {
        foreach ($mode in @(1,0)) {
            $c.ReadoutMode = [int16]$mode
            $expectedFormat = if ($mode -eq 1) { 3 } else { 1 }
            $width = $c.CameraXSize; $height = $c.CameraYSize
            $timer = [Diagnostics.Stopwatch]::StartNew()
            $c.StartExposure(2.0,$true)
            $during = Read-CameraFormat
            if ($during -ne $expectedFormat) { throw "Wrong camera format during capture: $during expected=$expectedFormat" }
            while (!$c.ImageReady) {
                if ($timer.Elapsed.TotalSeconds -gt 30) { throw 'Capture exceeded 30 seconds' }
                Start-Sleep -Milliseconds 100
            }
            $image = $c.ImageArray
            $elapsed = $timer.Elapsed.TotalSeconds
            $after = Read-CameraFormat
            if ($after -ne $initial) { throw "Camera format was not restored: $after" }
            # Some existing native profiles include sensor padding in CameraXSize.
            # The RAW decoder returns fewer columns; never require padding data.
            if ($image.Rank -ne 2 -or $image.GetLength(0) -ne $c.NumX -or $image.GetLength(1) -ne $c.NumY -or ($mode -eq 1 -and ($image.GetLength(0) -ne $width -or $image.GetLength(1) -ne $height))) { throw 'Wrong image dimensions' }
            if ([Math]::Abs($c.LastExposureDuration-2) -gt 0.1) { throw "Wrong actual exposure: $($c.LastExposureDuration)" }
            $row = [pscustomobject]@{Cycle=$cycle; Mode=$c.ReadoutModes[$mode]; Seconds=[Math]::Round($elapsed,3); Width=$image.GetLength(0); Height=$image.GetLength(1); Sensor=$c.SensorType.ToString(); MaxADU=$c.MaxADU; DuringFormat=$during; AfterFormat=$after; ActualExposure=$c.LastExposureDuration}
            $row | ConvertTo-Json -Compress
            $results += $row
            $image=$null
            [GC]::Collect()
        }
    }
    "PASS: $($results.Count) captures. JPEG and RAW selected per frame; camera returned to RAW after every download."
} finally {
    if ($c.Connected) { $c.Connected=$false }
    $c.Dispose()
}
