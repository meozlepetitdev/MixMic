$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$previewArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$previewPath = Join-Path $root 'out\IslandPreview.exe'
& $compiler @previewArgs /target:exe /main:MixMic.IslandPreview ("/out:" + $previewPath) (Join-Path $root 'tests\IslandPreview.cs') (Join-Path $root 'dev\fixtures\DemoSleeves.cs')
if ($LASTEXITCODE -ne 0) { throw 'Preview compilation failed' }
Push-Location $root
try {
    & $previewPath
    if ($LASTEXITCODE -ne 0) { throw 'Preview rendering failed' }
    node tools/preview-island.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Preview export failed' }
} finally { Pop-Location }
