$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Run build.cmd once to install the pinned Roslyn compiler.' }

$folder = Join-Path $root 'out\StereoCapture'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$view = Join-Path $root 'src\MixMic\WristView.cs'
$dimensions = @(Select-String -LiteralPath $view -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Watch dimensions missing in WristView.cs.' }
$stub = Join-Path $folder 'CaptureDimensions.cs'
Set-Content -LiteralPath $stub -Value @(
    'namespace MixMic { internal static class WristView {'
    $dimensions | ForEach-Object { $_.Line }
    '} }'
)
$exe = Join-Path $folder 'StereoCaptureTests.exe'
$files = @('src\MixMic\Pose.cs','src\MixMic\L.cs','src\MixMic\GpuTexture.cs',
    'src\MixMic\StereoCapture.cs','tests\StereoCaptureTests.cs') | ForEach-Object { Join-Path $root $_ }
& $compiler /nologo /target:exe /platform:x64 /unsafe /optimize+ /langversion:14.0 /reference:System.Drawing.dll ("/out:" + $exe) @files $stub
if ($LASTEXITCODE -ne 0) { throw "Stereo readback compilation failed ($LASTEXITCODE)." }
& $exe
if ($LASTEXITCODE -ne 0) { throw "Stereo readback test failed ($LASTEXITCODE)." }
