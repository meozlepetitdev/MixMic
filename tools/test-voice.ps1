$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin = Join-Path $root 'out\VoiceTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.VoiceTests ("/out:" + $testBin) (Join-Path $root 'tests\VoiceTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $testBin
if ($LASTEXITCODE -ne 0) { throw 'Voice tests failed' }
