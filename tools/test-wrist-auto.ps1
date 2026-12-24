$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Run build.cmd once to install the pinned Roslyn compiler.' }

# Compile only the production geometry and the test runner. No VR runtime or microphone.
$view = Join-Path $root 'src\MixMic\WristView.cs'
$dimensions = @(Select-String -LiteralPath $view -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Watch dimensions missing in WristView.cs.' }
$scratch = Join-Path ([System.IO.Path]::GetTempPath()) ('MixMic-auto-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$stub = Join-Path $scratch 'WristViewDimensions.cs'
$exe = Join-Path $scratch 'WristAutoTests.exe'
$out = Join-Path $root 'out'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$sources = @('src\MixMic\Pose.cs','src\MixMic\WristAuto.cs','tests\WristAutoTests.cs') | ForEach-Object { Join-Path $root $_ }
try {
    Set-Content -LiteralPath $stub -Value @(
        'namespace MixMic { internal static class WristView {'
        $dimensions | ForEach-Object { $_.Line }
        '} }'
    )
    & $compiler /nologo /target:exe /optimize+ /langversion:14.0 /reference:System.Drawing.dll ("/out:" + $exe) @sources $stub
    if ($LASTEXITCODE -ne 0) { throw "Auto watch test compilation failed ($LASTEXITCODE)." }
    & $exe (Join-Path $out 'Precision-Auto.md')
    if ($LASTEXITCODE -ne 0) { throw "Auto watch tests failed ($LASTEXITCODE)." }
}
finally {
    foreach ($file in @($stub, $exe)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }
    Remove-Item -LiteralPath $scratch
}
