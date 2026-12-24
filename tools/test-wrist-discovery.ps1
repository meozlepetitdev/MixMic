$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
$source = Join-Path $root 'src\MixMic\WristDiscovery.cs'
$pose = Join-Path $root 'src\MixMic\Pose.cs'
$auto = Join-Path $root 'src\MixMic\WristAuto.cs'
$view = Join-Path $root 'src\MixMic\WristView.cs'
$dimensions = @(Select-String -LiteralPath $view -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Watch dimensions missing in WristView.cs.' }
$tests = Join-Path $root 'tests\WristDiscoveryTests.cs'
$scratch = Join-Path ([System.IO.Path]::GetTempPath()) ('MixMic-query-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$exe=Join-Path $scratch 'WristDiscoveryTests.exe'
$stub=Join-Path $scratch 'WristViewDimensions.cs'
try {
    Set-Content -LiteralPath $stub -Value @(
        'namespace MixMic { internal static class WristView {'
        $dimensions | ForEach-Object { $_.Line }
        '} }'
    )
    & $compiler /nologo /target:exe /optimize+ /langversion:14.0 /reference:System.Web.Extensions.dll /reference:System.Drawing.dll ("/out:" + $exe) $source $tests $auto $pose $stub
    if ($LASTEXITCODE) { throw 'OSCQuery test compilation failed.' }
    & $exe $scratch
    if ($LASTEXITCODE) { throw 'OSCQuery tests failed.' }
}
finally {
    foreach ($file in @((Join-Path $scratch 'output_log_demo.txt'),$exe,$stub)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }
    Remove-Item -LiteralPath $scratch
}
