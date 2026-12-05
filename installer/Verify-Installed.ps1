$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class SonyInstallerVerification {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern IntPtr LoadLibrary(string path);
 [DllImport("kernel32.dll",CharSet=CharSet.Ansi)] public static extern IntPtr GetProcAddress(IntPtr handle,string name);
 [DllImport("kernel32.dll")] public static extern bool FreeLibrary(IntPtr handle);
 [DllImport("mscoree.dll",CharSet=CharSet.Unicode)] [return:MarshalAs(UnmanagedType.Bool)] public static extern bool StrongNameSignatureVerificationEx(string path,bool force,out bool verified);
}
'@
$camera=$null
$module=[IntPtr]::Zero
try {
    $camera=New-Object -ComObject ASCOM.SonyMirrorless.Camera
    $assembly=$camera.GetType().Assembly
    if ($assembly.GetName().Version.ToString() -ne '6.4.0.48') { throw 'Wrong registered driver version.' }
    $verified=$false
    if (![SonyInstallerVerification]::StrongNameSignatureVerificationEx($assembly.Location,$true,[ref]$verified) -or !$verified) { throw 'Driver strong name verification failed.' }
    $module=[SonyInstallerVerification]::LoadLibrary((Join-Path ([Environment]::SystemDirectory) 'SonyMTPCamera.dll'))
    if($module -eq [IntPtr]::Zero){throw "Native library load failed: $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"}
    foreach($method in $assembly.GetType('ASCOM.SonyMirrorless.SonyCommon').GetMethods([Reflection.BindingFlags]'Public,NonPublic,Static')) {
        $attributes=@($method.GetCustomAttributes([Runtime.InteropServices.DllImportAttribute],$false))
        if($attributes.Count -and [SonyInstallerVerification]::GetProcAddress($module,$attributes[0].EntryPoint) -eq [IntPtr]::Zero){throw "Native export missing: $($attributes[0].EntryPoint)"}
    }
    if($camera.SupportedActions -notcontains 'Sony.GetLastJpeg'){throw 'JPEG snapshot action missing.'}
    "PASS: COM activation, native exports and strong name; x64=$([Environment]::Is64BitProcess)"
} finally {
    if($camera){$camera.Dispose()}
    if($module -ne [IntPtr]::Zero){[void][SonyInstallerVerification]::FreeLibrary($module)}
}
