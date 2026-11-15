# Exercise the actual bounds parser extracted from the patched native source.
param([string]$NativeSourceRoot = (Get-Content (Join-Path $env:LOCALAPPDATA 'SonyDriverBuild\NativeAuto\source-path.txt')))
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $NativeSourceRoot 'SonyMTPCamera\CameraSettings.cpp'))
$start = $source.IndexOf('namespace {')
$end = $source.IndexOf('CameraSettings::CameraSettings()')
if ($start -lt 0 -or $end -le $start) { throw 'Patched parser not found.' }
$parser = $source.Substring($start,$end-$start)
$test = @'
#include <Windows.h>
#include <stdexcept>
#include <vector>
#include <string>
#include <iostream>
class CameraException : public std::runtime_error {
public: CameraException(const wchar_t*) : std::runtime_error("descriptor rejected") {}
};
'@ + $parser + @'
void Check(bool ok) { if (!ok) throw std::runtime_error("test assertion failed"); }
int main() {
    WORD type;
    // UINT8, enum form, default=1, current=3, enum=[1,2,3].
    std::vector<BYTE> e = {0x53,0xd2,2,0,1,1,1,3,2,3,0,1,2,3};
    Check(PropertyEnd(e.data(),0,(DWORD)e.size(),type)==e.size() && type==2);
    for (DWORD n=0;n<e.size();++n) {
        bool rejected=false;
        try { PropertyEnd(e.data(),0,n,type); } catch (const CameraException&) { rejected=true; }
        Check(rejected);
    }
    auto extended=e; extended.insert(extended.end(),{2,0,1,3});
    Check(PropertyEnd(extended.data(),0,(DWORD)extended.size(),type)==extended.size());
    auto next=e; next.insert(next.end(),{0x04,0x50,2,0,0,0,1,1,0});
    Check(PropertyEnd(next.data(),0,(DWORD)next.size(),type)==e.size());
    // Range UINT32, UTF16 strings, UINT64 scalars and UINT8 arrays.
    std::vector<BYTE> range={0x0d,0xd2,6,0,1,1};
    range.insert(range.end(),8,0); range.push_back(1); range.insert(range.end(),12,0);
    Check(PropertyEnd(range.data(),0,(DWORD)range.size(),type)==range.size());
    std::vector<BYTE> str={1,0xd2,0xff,0xff,0,0,2,'a',0,0,0,0,0};
    Check(PropertyEnd(str.data(),0,(DWORD)str.size(),type)==str.size());
    std::vector<BYTE> large={1,0xd2,8,0,0,0}; large.insert(large.end(),17,0);
    Check(PropertyEnd(large.data(),0,(DWORD)large.size(),type)==large.size());
    std::vector<BYTE> array={1,0xd2,2,0xa0,0,0,1,0,0,0,42,0,0,0,0,0};
    Check(PropertyEnd(array.data(),0,(DWORD)array.size(),type)==array.size());
    array[6]=array[7]=array[8]=array[9]=0xff;
    bool rejected=false;
    try { PropertyEnd(array.data(),0,(DWORD)array.size(),type); } catch(const CameraException&) { rejected=true; }
    Check(rejected);
    std::cout << "PASS: descriptor bounds, truncated data, enum extension, next property, range, string, uint64, array overflow." << std::endl;
}
'@
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$version = (Get-Content "$vs\VC\Auxiliary\Build\Microsoft.VCToolsVersion.default.txt").Trim()
$vc = "$vs\VC\Tools\MSVC\$version"
$sdk = "${env:ProgramFiles(x86)}\Windows Kits\10"
$out = Join-Path $env:LOCALAPPDATA 'SonyDriverBuild\NativeParserTest'
New-Item -ItemType Directory -Force $out | Out-Null
[IO.File]::WriteAllText("$out\test.cpp",$test)
& "$vc\bin\Hostx64\x64\cl.exe" /nologo /EHsc /std:c++20 "/I$vc\include" "/I$sdk\Include\10.0.22621.0\ucrt" "/I$sdk\Include\10.0.22621.0\um" "/I$sdk\Include\10.0.22621.0\shared" "$out\test.cpp" "/Fo$out\test.obj" "/Fe$out\test.exe" /link "/LIBPATH:$vc\lib\x64" "/LIBPATH:$sdk\Lib\10.0.22621.0\ucrt\x64" "/LIBPATH:$sdk\Lib\10.0.22621.0\um\x64"
if ($LASTEXITCODE) { throw 'Parser test compilation failed.' }
& "$out\test.exe"
if ($LASTEXITCODE) { throw 'Parser tests failed.' }
