$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
$testArgs = $compilerArgs | Where-Object {$_ -notmatch '^/(out|target):'}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = 'MixMic-update-test-' + [Guid]::NewGuid().ToString('N')
$folder = New-Item -ItemType Directory -Path (Join-Path $tempRoot $name)
try {
    $testBin = Join-Path $folder.FullName 'RecoveryTests.exe'
    & $compiler @testArgs /target:exe /main:MixMic.UpdateRecoveryTests ("/out:" + $testBin) (Join-Path $root 'tests\UpdateRecoveryTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
    & $testBin
    if ($LASTEXITCODE -ne 0) { throw 'Update recovery tests failed' }
} finally {
    $resolved = (Resolve-Path -LiteralPath $folder.FullName).Path
    if ($resolved -eq (Join-Path $tempRoot $name)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
