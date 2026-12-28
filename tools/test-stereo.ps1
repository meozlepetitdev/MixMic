$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin = Join-Path $root 'out\StereoTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.StereoTests ("/out:" + $testBin) (Join-Path $root 'tests\StereoTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $testBin
if ($LASTEXITCODE -ne 0) { throw 'Stereo tests failed' }
