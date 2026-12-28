param(
    [string]$Profile = 'MMW4_L_FFCE0000FFDD0000000000007FFF10CC012C010400B40672',
    [double]$GlassMm = 0
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Run build.cmd once to install the pinned Roslyn compiler.' }
$dir = Join-Path $root 'out\Prototype-A'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$view = Join-Path $root 'src\MixMic\WristView.cs'
$dimensions = @(Select-String -LiteralPath $view -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Watch dimensions missing in WristView.cs.' }
$stub = Join-Path $dir 'SweepDimensions.cs'
$exe = Join-Path $dir 'WristSweepTests.exe'
$files = 'src\MixMic\Pose.cs','src\MixMic\WristAuto.cs','src\MixMic\WristTriad.cs','tests\WristSweepTests.cs'
$sources = $files | ForEach-Object { Join-Path $root $_ }
Set-Content -LiteralPath $stub -Value @(
    'namespace MixMic { internal static class WristView {'
    $dimensions | ForEach-Object { $_.Line }
    '} }'
)
& $compiler /nologo /target:exe /optimize+ /langversion:14.0 /reference:System.Drawing.dll ("/out:" + $exe) @sources $stub
if ($LASTEXITCODE -ne 0) { throw "Sweep compilation failed ($LASTEXITCODE)." }
& $exe $dir $Profile ($GlassMm.ToString([Globalization.CultureInfo]::InvariantCulture))
if ($LASTEXITCODE -ne 0) { throw "Sweep failed ($LASTEXITCODE)." }
