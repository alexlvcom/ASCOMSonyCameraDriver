$ErrorActionPreference = 'Stop'
$cache = Join-Path $env:LOCALAPPDATA 'SonyDriverBuild\Toolchain'
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($package in @(@('microsoft.netframework.referenceassemblies.net40','1.0.3'), @('microsoft.net.compilers.toolset','4.14.0'))) {
    $name, $version = $package
    $target = Join-Path $cache "$name.$version"
    if (!(Test-Path $target)) {
        New-Item -ItemType Directory -Force $cache | Out-Null
        $zip = Join-Path $cache "$name.$version.nupkg"
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$name/$version/$name.$version.nupkg" -OutFile $zip -UseBasicParsing
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $target)
    }
}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "$PSScriptRoot\ASCOMSonyCameraDriver\ASCOMSonyCameraDriver.csproj" /t:Rebuild /p:Configuration=Release /p:RegisterForComInterop=false "/p:TargetFrameworkRootPath=$cache\microsoft.netframework.referenceassemblies.net40.1.0.3\build\" "/p:FrameworkPathOverride=$cache\microsoft.netframework.referenceassemblies.net40.1.0.3\build\.NETFramework\v4.0" "/p:CscToolPath=$cache\microsoft.net.compilers.toolset.4.14.0\tasks\net472" /v:minimal /nologo
if ($LASTEXITCODE) { throw 'Release build failed.' }
$dll = Join-Path $PSScriptRoot 'ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.dll'
$identity = [Reflection.AssemblyName]::GetAssemblyName($dll)
$token = ($identity.GetPublicKeyToken() | ForEach-Object { $_.ToString('x2') }) -join ''
if ($token -ne '5a596dde3293c610') { throw 'Unexpected strong name key.' }
if (!('SonyBuildStrongName' -as [type])) {
    Add-Type @'
using System.Runtime.InteropServices;
public static class SonyBuildStrongName {
 [DllImport("mscoree.dll", CharSet=CharSet.Unicode)]
 [return: MarshalAs(UnmanagedType.Bool)]
 public static extern bool StrongNameSignatureVerificationEx(string path, bool force, out bool verified);
}
'@
}
$verified = $false
if (![SonyBuildStrongName]::StrongNameSignatureVerificationEx($dll,$true,[ref]$verified) -or !$verified) { throw 'Strong name signature verification failed.' }
$identity.FullName
Get-FileHash $dll -Algorithm SHA256
