$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$testBin = Join-Path $root 'out\WallpaperTests.exe'
& $compiler @testArgs /target:exe /main:MixMic.WallpaperTests ("/out:" + $testBin) (Join-Path $root 'tests\WallpaperTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $testBin
if ($LASTEXITCODE -ne 0) { throw 'Wallpaper tests failed' }
