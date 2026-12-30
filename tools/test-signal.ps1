param([string]$FeedFile)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs=$compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin=Join-Path $root 'out\SignalTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.SignalTests ("/out:" + $testBin) (Join-Path $root 'tests\SignalTests.cs')
if ($LASTEXITCODE -ne 0) {throw 'Signal test compilation failed'}
if ($FeedFile) { & $testBin $FeedFile } else { & $testBin }
if ($LASTEXITCODE -ne 0) {throw 'Signal tests failed'}
