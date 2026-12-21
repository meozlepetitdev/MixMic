$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin = Join-Path $root 'out\WristViewTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.WristViewTests ("/out:" + $testBin) (Join-Path $root 'tests\WristViewTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $testBin
if ($LASTEXITCODE -ne 0) { throw 'Wrist tests failed' }
