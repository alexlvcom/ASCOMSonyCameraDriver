# Run once under each Windows PowerShell architecture. Does not open a camera.
param([string]$NativeDirectory = [Environment]::SystemDirectory)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class SonyNativeExports {
 [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] public static extern IntPtr LoadLibrary(string path);
 [DllImport("kernel32.dll", CharSet=CharSet.Ansi, ExactSpelling=true)] public static extern IntPtr GetProcAddress(IntPtr module, string name);
 [DllImport("kernel32.dll")] public static extern bool FreeLibrary(IntPtr module);
}
'@
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.dll'))
$module = [SonyNativeExports]::LoadLibrary((Join-Path $NativeDirectory 'SonyMTPCamera.dll'))
if ($module -eq [IntPtr]::Zero) { throw 'Native DLL failed to load.' }
try {
    $count = 0
    foreach ($method in $assembly.GetType('ASCOM.SonyMirrorless.SonyCommon').GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic')) {
        $attr = @($method.GetCustomAttributes([Runtime.InteropServices.DllImportAttribute], $false))
        if ($attr.Count -eq 0) { continue }
        $name = $attr[0].EntryPoint
        if ([SonyNativeExports]::GetProcAddress($module, $name) -eq [IntPtr]::Zero) { throw "Missing native export: $name" }
        $count++
    }
    $info = $assembly.GetType('ASCOM.SonyMirrorless.SonyCommon+ImageInfo')
    $expectedSize = if ([Environment]::Is64BitProcess) { 56 } else { 48 }
    $actualSize = [Runtime.InteropServices.Marshal]::SizeOf([type]$info)
    if ($actualSize -ne $expectedSize) { throw "ImageInfo ABI size mismatch: $actualSize" }
    "PASS: x64=$([Environment]::Is64BitProcess), $count native exports, ImageInfo=$actualSize bytes."
} finally { [void][SonyNativeExports]::FreeLibrary($module) }
