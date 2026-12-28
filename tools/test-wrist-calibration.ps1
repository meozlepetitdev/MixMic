$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin = Join-Path $root 'out\WristCalibrationTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.WristCalibrationTests ("/out:" + $testBin) (Join-Path $root 'tests\WristCalibrationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $testBin
if ($LASTEXITCODE -ne 0) { throw 'Calibration tests failed' }
