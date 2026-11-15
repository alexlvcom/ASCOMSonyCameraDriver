param([Parameter(Mandatory=$true)][string]$PackageRoot)
$ErrorActionPreference='Stop'
$files=Get-Content (Join-Path $PackageRoot 'manifest.json') -Raw|ConvertFrom-Json
$count=0
foreach($file in $files){
    if($file.Path -isnot [string]){throw 'Invalid manifest path'}
    if((Get-FileHash -LiteralPath (Join-Path $PackageRoot $file.Path)).Hash -ne $file.SHA256){throw "Hash mismatch: $($file.Path)"}
    $count++
}
if($count -lt 10){throw 'Incomplete payload'}
"PASS: $count package files, Windows PowerShell $($PSVersionTable.PSVersion)"
