$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
Push-Location $root
try {
    $testArgs=$compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
    $bin=Join-Path $root 'out\WristLyricsPreview.exe'
    & $compiler @testArgs /target:exe /main:MixMic.WristLyricsPreview ("/out:" + $bin) tests\WristLyricsPreview.cs
    if ($LASTEXITCODE -ne 0) {throw 'Preview compilation failed'}
    & $bin
    if ($LASTEXITCODE -ne 0) {throw 'Preview checks failed'}
} finally {Pop-Location}
