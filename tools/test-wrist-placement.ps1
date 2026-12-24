$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
$pose = Join-Path $root 'src\MixMic\Pose.cs'
$osc = Join-Path $root 'src\MixMic\WristOsc.cs'
$view = Join-Path $root 'src\MixMic\WristView.cs'
$tests = Join-Path $root 'tests\WristPlacementTests.cs'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Compilateur Roslyn absent. Lancez build.cmd une fois pour installer la version épinglée.'
}

# Pose uses these production dimensions to map a point on the overlay to a pixel.
# The VR and GDI+ view do not need to start for the geometry tests.
$dimensions = @(Select-String -LiteralPath $view -Pattern '^\s*public const (int|float) (W|H|WidthMeters|HeightMeters)\s*=')
if ($dimensions.Count -ne 4) { throw 'Les dimensions du cadran sont introuvables dans WristView.cs.' }

$scratch = Join-Path ([System.IO.Path]::GetTempPath()) ('MixMic-wrist-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$viewDimensions = Join-Path $scratch 'WristViewDimensions.cs'
$output = Join-Path $scratch 'WristPlacementTests.exe'
try {
    Set-Content -LiteralPath $viewDimensions -Value @(
        'namespace MixMic { internal static class WristView {'
        $dimensions | ForEach-Object { $_.Line }
        '} }'
    )
    & $compiler /nologo /target:exe /optimize+ /langversion:14.0 /reference:System.Drawing.dll ("/out:" + $output) $pose $osc $tests $viewDimensions
    if ($LASTEXITCODE -ne 0) { throw "Compilation du test de placement échouée ($LASTEXITCODE)." }
    & $output
    if ($LASTEXITCODE -ne 0) { throw "Test de placement échoué ($LASTEXITCODE)." }
}
finally {
    foreach ($file in @($viewDimensions, $output)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }
    Remove-Item -LiteralPath $scratch
}
