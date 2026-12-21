$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
$spring = Join-Path $root 'src\MixMic\MotionSpring.cs'
$tests = Join-Path $root 'tests\MotionSpringTests.cs'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Compilateur Roslyn absent. Lancez build.cmd une fois pour installer la version épinglée.'
}
if (-not (Test-Path -LiteralPath $spring)) { throw 'MotionSpring.cs est absent.' }
$output = Join-Path ([System.IO.Path]::GetTempPath()) ('MixMic-motion-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /target:exe /optimize+ /langversion:14.0 ("/out:" + $output) $spring $tests
    if ($LASTEXITCODE -ne 0) { throw "Compilation des tests échouée ($LASTEXITCODE)." }
    & $output
    if ($LASTEXITCODE -ne 0) { throw "Tests des ressorts échoués ($LASTEXITCODE)." }
}
finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Force }
}
