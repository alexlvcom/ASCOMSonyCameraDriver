# Run with Windows PowerShell 5.1. Does not open or use a camera.
$ErrorActionPreference = 'Stop'
$dll = Join-Path $PSScriptRoot 'ASCOMSonyCameraDriver\bin\Release\ASCOM.SonyMirrorless.Camera.dll'
$assembly = [Reflection.Assembly]::LoadFrom($dll)
$imageType = $assembly.GetType('ASCOM.SonyMirrorless.SonyImage')
$infoType = $assembly.GetType('ASCOM.SonyMirrorless.SonyCommon+ImageInfo')
function New-TestImage([byte[]]$Bytes, [uint32]$Width, [uint32]$Height) {
    $info = [Activator]::CreateInstance($infoType)
    $info.ImageSize = $Bytes.Length
    $info.Width = $Width
    $info.Height = $Height
    $info.ImageMode = 1
    $info.Status = 4
    # SonyImage owns and frees this CoTaskMem allocation, including on failure.
    $info.ImageData = [Runtime.InteropServices.Marshal]::AllocCoTaskMem($Bytes.Length)
    [Runtime.InteropServices.Marshal]::Copy($Bytes, 0, $info.ImageData, $Bytes.Length)
    return [Activator]::CreateInstance($imageType, [object[]]@([uint32]0, $info, [int]2, [int16]1, $null, [int]0, [int]0, [int]255))
}
$first = New-TestImage ([byte[]]@(1,0,2,0,3,0,4,0)) 2 2
if ($first.BAYER[0,1] -ne 1 -or $first.BAYER[1,0] -ne 4) { throw 'RAW conversion or vertical orientation failed.' }
$second = New-TestImage ([byte[]]@(8,0,7,0,6,0,5,0)) 2 2
if ($first.BAYER[0,1] -ne 1 -or $second.BAYER[0,1] -ne 8) { throw 'Images share mutable buffers.' }
$rejected = $false
try { $null = New-TestImage ([byte[]]@(1,0)) 2 2 }
catch {
    $exception = $_.Exception
    while ($exception.InnerException) { $exception = $exception.InnerException }
    if ($exception -isnot [IO.InvalidDataException]) { throw }
    $rejected = $true
}
if (!$rejected) { throw 'Malformed native image was accepted.' }
'PASS: RAW values, orientation, isolated buffers, malformed native image rejection.'
Add-Type -AssemblyName System.Drawing
$bitmap = New-Object Drawing.Bitmap 64,64
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$stream = New-Object IO.MemoryStream
try {
    $graphics.Clear([Drawing.Color]::Red)
    $graphics.FillRectangle([Drawing.Brushes]::Lime,32,0,32,32)
    $graphics.FillRectangle([Drawing.Brushes]::Blue,0,32,32,32)
    $graphics.FillRectangle([Drawing.Brushes]::White,32,32,32,32)
    $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Jpeg)
    $jpeg = $stream.ToArray()
} finally { $graphics.Dispose(); $bitmap.Dispose(); $stream.Dispose() }
$info = [Activator]::CreateInstance($infoType)
$info.ImageMode=0x100; $info.Status=4; $info.ImageSize=$jpeg.Length
$info.Width=64; $info.Height=64
$info.ImageData=[Runtime.InteropServices.Marshal]::AllocCoTaskMem($jpeg.Length)
[Runtime.InteropServices.Marshal]::Copy($jpeg,0,$info.ImageData,$jpeg.Length)
$image=[Activator]::CreateInstance($imageType,[object[]]@([uint32]0,$info,[int]2,[int16]3,$null,[int]64,[int]64,[int]255))
$original=$imageType.GetField('OriginalPreview',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($image)
if([Convert]::ToBase64String($original) -ne [Convert]::ToBase64String($jpeg)){throw 'Original compressed JPEG was not retained after conversion'}
'PASS: original compressed JPEG bytes retained for snapshot saving.'
foreach($sample in @(@(16,16,54),@(48,16,183),@(16,48,19),@(48,48,255))){
    $x=[int]$sample[0]; $y=[int]$sample[1]
    $value=$image.BAYER[$x,$y]
    if([Math]::Abs($value-$sample[2]) -gt 5){throw 'JPEG luminance or orientation failed'}
}
$decode=$assembly.GetType('ASCOM.SonyMirrorless.JpegDecoder').GetMethod('Decode',[Reflection.BindingFlags]'Static,NonPublic')
$scaled=$decode.Invoke($null,[object[]]@($jpeg,64,64,16383))
foreach($point in @(@(16,16),@(48,16),@(16,48),@(48,48))){
    $expected=[int][Math]::Floor(($image.BAYER[$point[0],$point[1]]*16383+127)/255)
    if($scaled[$point[0],$point[1]] -ne $expected){throw 'JPEG scaling to the RAW numeric range failed'}
}
'PASS: JPEG scaling preserves luminance in the 14-bit numeric range.'
foreach($input in @(@($jpeg,32,32),@([byte[]]@(0,0,0,0),64,64))){
    $rejected=$false
    try { $null=$decode.Invoke($null,[object[]]@([byte[]]$input[0],[int]$input[1],[int]$input[2],[int]255)) }
    catch { $ex=$_.Exception;while($ex.InnerException){$ex=$ex.InnerException}; if($ex -isnot [IO.InvalidDataException]){throw};$rejected=$true }
    if(!$rejected){throw 'Invalid JPEG or wrong resolution accepted'}
}
'PASS: JPEG passthrough decoding, monochrome values/orientation, invalid data and wrong resolution rejection.'
