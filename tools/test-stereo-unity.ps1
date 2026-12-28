$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
$frames = Join-Path $root 'out\AnchorTest\Library\MixMicStereo-v1.gz'
if (-not (Test-Path -LiteralPath $frames)) { throw 'Run MixMic.Editor.AutoIntegration.Prototype in the disposable AnchorTest fixture first.' }
$folder = Join-Path $root 'out\StereoUnity'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$dimensions = @(Select-String -LiteralPath (Join-Path $root 'src\MixMic\WristView.cs') -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Watch dimensions missing in WristView.cs.' }
$stub = Join-Path $folder 'UnityDimensions.cs'
Set-Content -LiteralPath $stub -Value @(
    'namespace MixMic { internal static class WristView {'
    $dimensions | ForEach-Object { $_.Line }
    '} }'
)
$exe = Join-Path $folder 'UnityStereoTests.exe'
$files = @('src\MixMic\Pose.cs','src\MixMic\L.cs','src\MixMic\GpuTexture.cs','src\MixMic\StereoCapture.cs',
    'src\MixMic\WristRim.cs','src\MixMic\StereoGeometry.cs','src\MixMic\StereoAlignment.cs','tests\StereoCaptureTests.cs','tests\UnityStereoTests.cs') |
    ForEach-Object { Join-Path $root $_ }
& $compiler /nologo /target:exe /main:MixMic.UnityStereoTests /platform:x64 /unsafe /optimize+ /langversion:14.0 /reference:System.Drawing.dll ("/out:" + $exe) @files $stub
if ($LASTEXITCODE -ne 0) { throw "Unity stereo test compilation failed ($LASTEXITCODE)." }
& $exe $frames
if ($LASTEXITCODE -ne 0) { throw "Unity stereo test failed ($LASTEXITCODE)." }
