$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$preview = Join-Path $root 'out\WristMotionPreview.exe'
& $compiler @testArgs /target:exe /main:MixMic.WristMotionPreview ("/out:" + $preview) (Join-Path $root 'tests\WristMotionPreview.cs')
if ($LASTEXITCODE -ne 0) { throw 'Preview compilation failed' }
Push-Location $root
try {
    & $preview
    if ($LASTEXITCODE -ne 0) { throw 'Preview rendering failed' }
} finally { Pop-Location }
