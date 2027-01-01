$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
$output = Join-Path $root 'out\FrameBudgetTests.exe'
$files = 'FrameBudget.cs','Perf.cs','ProcRow.cs' | ForEach-Object {Join-Path $root "src\MixMic\$_"}
& $compiler /nologo /target:exe /platform:x64 /optimize+ /langversion:14.0 ("/out:" + $output) @files (Join-Path $root 'tests\FrameBudgetTests.cs')
if ($LASTEXITCODE -ne 0) {throw 'Frame pacing test compilation failed'}
& $output
if ($LASTEXITCODE -ne 0) {throw 'Frame pacing checks failed'}
