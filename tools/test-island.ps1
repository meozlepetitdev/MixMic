param([switch]$Socket)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs=$compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin=Join-Path $root 'out\IslandTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.IslandTests ("/out:" + $testBin) (Join-Path $root 'tests\IslandTests.cs')
if ($LASTEXITCODE -ne 0) {throw 'Island test compilation failed'}
if ($Socket) { & $testBin --socket } else { & $testBin }
if ($LASTEXITCODE -ne 0) {throw 'Island tests failed'}
