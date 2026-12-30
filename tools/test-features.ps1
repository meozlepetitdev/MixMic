param([switch]$Socket)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
Push-Location $root
try {
    $testArgs=$compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
    $bin=Join-Path $root 'out\SmartFeaturesTests.exe'
    & $compiler @testArgs /target:exe /main:MixMic.SmartFeaturesTests ("/out:" + $bin) tests\SmartFeaturesTests.cs tests\SmartAudioTests.cs
    if ($LASTEXITCODE -ne 0) {throw 'Feature test compilation failed'}
    if ($Socket) {& $bin --socket} else {& $bin}
    if ($LASTEXITCODE -ne 0) {throw 'Feature tests failed'}
} finally {Pop-Location}
