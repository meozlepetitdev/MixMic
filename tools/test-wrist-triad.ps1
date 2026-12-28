$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Run build.cmd once to install the pinned Roslyn compiler.' }

$folder = Join-Path $root 'out\triad-tests'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$view = Join-Path $root 'src\MixMic\WristView.cs'
$dimensions = @(Select-String -LiteralPath $view -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Watch dimensions missing in WristView.cs.' }
$stub = Join-Path $folder 'WristViewDimensions.cs'
Set-Content -LiteralPath $stub -Value @(
    'namespace MixMic { internal static class WristView {'
    $dimensions | ForEach-Object { $_.Line }
    '} }'
)
$exe = Join-Path $folder 'WristTriadTests.exe'
$files = @('src\MixMic\Pose.cs','src\MixMic\WristAuto.cs','src\MixMic\WristTriad.cs','tests\WristTriadTests.cs') |
    ForEach-Object { Join-Path $root $_ }
& $compiler /nologo /target:exe /optimize+ /langversion:14.0 /reference:System.Drawing.dll ("/out:" + $exe) @files $stub
if ($LASTEXITCODE -ne 0) { throw "Triad geometry test compilation failed ($LASTEXITCODE)." }
& $exe
if ($LASTEXITCODE -ne 0) { throw "Triad geometry tests failed ($LASTEXITCODE)." }
