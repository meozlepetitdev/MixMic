param(
    [switch]$Release
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Get-FileSha256([string]$Path) {
    $stream = [System.IO.File]::OpenRead($Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
        $stream.Dispose()
    }
}

$root = Split-Path -Parent $PSScriptRoot
$versionLine = Select-String -Path (Join-Path $root 'src\Properties\AssemblyInfo.cs') -Pattern 'AssemblyInformationalVersion\("([0-9.]+)"\)'
if (-not $versionLine -or $versionLine.Matches.Count -eq 0) {
    throw 'Could not read the app version from AssemblyInfo.cs.'
}
$version = $versionLine.Matches[0].Groups[1].Value

$compilerVersion = '5.12.0'
$compilerRoot = Join-Path $root "build-tools\roslyn-$compilerVersion"
$compiler = Join-Path $compilerRoot 'package\tasks\net472\csc.exe'
$package = Join-Path $compilerRoot "Microsoft.Net.Compilers.Toolset.$compilerVersion.nupkg"
$expectedHash = '1a498048ddc7bd5fdc2883e7c77f733a3727693e88518851cf8a8ef93cb5fa8d'

if (-not (Test-Path $compiler)) {
    New-Item -ItemType Directory -Force -Path $compilerRoot | Out-Null
    $packageUrl = "https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/$compilerVersion/microsoft.net.compilers.toolset.$compilerVersion.nupkg"
    Invoke-WebRequest -Uri $packageUrl -OutFile $package -UseBasicParsing
    $actualHash = Get-FileSha256 $package
    if ($actualHash -ne $expectedHash) {
        throw "The downloaded compiler package checksum did not match the pinned value."
    }
    # Expand-Archive only accepts .zip extensions, while NuGet packages use .nupkg.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($package, (Join-Path $compilerRoot 'package'))
}

$winMetadata = Join-Path $env:windir 'System32\WinMetadata'
$referenceRoot = 'C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework'
$framework = Join-Path $referenceRoot 'v4.7.1'
if (-not (Test-Path $framework)) {
    $framework = Join-Path $referenceRoot 'v4.8'
}
if (-not (Test-Path $winMetadata)) {
    throw 'Windows metadata is missing. Build MixMic on Windows 11.'
}
if (-not (Test-Path $framework)) {
    throw 'The .NET Framework 4.7.1 or 4.8 Developer Pack is required.'
}

$facades = Join-Path $framework 'Facades'
$source = Join-Path $root 'src'
$runtime = Join-Path $root 'out\MixMic'
New-Item -ItemType Directory -Force -Path $runtime | Out-Null

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/unsafe',
    '/optimize+',
    '/langversion:14.0',
    ('/out:' + (Join-Path $runtime 'MixMic.exe')),
    ('/win32icon:' + (Join-Path $source 'app.ico')),
    ('/reference:' + (Join-Path $winMetadata 'Windows.Media.winmd')),
    ('/reference:' + (Join-Path $winMetadata 'Windows.Foundation.winmd')),
    ('/reference:' + (Join-Path $winMetadata 'Windows.Storage.winmd')),
    ('/reference:' + (Join-Path $facades 'System.Runtime.dll')),
    ('/reference:' + (Join-Path $facades 'System.Runtime.InteropServices.WindowsRuntime.dll')),
    ('/reference:' + (Join-Path $framework 'PresentationCore.dll')),
    ('/reference:' + (Join-Path $framework 'WindowsBase.dll')),
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Web.Extensions.dll',
    ('/reference:' + (Join-Path $framework 'Microsoft.VisualBasic.dll')),
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll'
)

foreach ($sound in Get-ChildItem (Join-Path $root 'assets\chimes') -Filter '*.wav' -File) {
    $compilerArgs += '/resource:' + $sound.FullName + ',Chime.' + $sound.Name
}
foreach ($resource in Get-ChildItem (Join-Path $root 'lang') -Filter 'lang.*.po' -File) {
    $compilerArgs += '/resource:' + $resource.FullName + ',' + $resource.Name
}
foreach ($font in Get-ChildItem (Join-Path $root 'assets\fonts') -Filter '*.ttf' -File) {
    $compilerArgs += '/resource:' + $font.FullName + ',Material.' + $font.Name
}
$compilerArgs += '/resource:' + (Join-Path $root 'assets\fonts\OFL.txt') + ',Material.OFL.txt'
$compilerArgs += '/resource:' + (Join-Path $root 'assets\fonts\Clock.bin') + ',Material.Clock.bin'
$compilerArgs += '/resource:' + (Join-Path $root 'assets\fonts\GoogleSansFlex-OFL.txt') + ',Material.GoogleSansFlex-OFL.txt'
$compilerArgs += Get-ChildItem $source -Filter '*.cs' -Recurse -File | ForEach-Object FullName

& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE."
}

Copy-Item -LiteralPath (Join-Path $source 'app.config') -Destination (Join-Path $runtime 'MixMic.exe.config') -Force
# Remove an existing model folder so repeated local builds cannot nest model/model.
$modelDestination = Join-Path $runtime 'model'
if (Test-Path -LiteralPath $modelDestination) {
    Remove-Item -LiteralPath $modelDestination -Recurse -Force
}
Copy-Item -LiteralPath (Join-Path $root 'model') -Destination (Join-Path $runtime 'model') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $runtime 'LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination (Join-Path $runtime 'THIRD-PARTY-NOTICES.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'docs\README-runtime.txt') -Destination (Join-Path $runtime 'README.txt') -Force

Write-Host "Built MixMic $version at $runtime"

if ($Release) {
    $dist = Join-Path $root 'dist'
    New-Item -ItemType Directory -Force -Path $dist | Out-Null
    $archive = Join-Path $dist "MixMic-$version.zip"
    # Windows PowerShell Compress-Archive may store backslashes. Updaters through
    # 1.7.0 require the literal MixMic/ prefix in the ZIP central directory.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Add-Type -AssemblyName System.IO.Compression
    $packageFiles = @('MixMic.exe', 'MixMic.exe.config', 'model/fastenhancer_b_spec.onnx',
                      'README.txt', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt')
    $tempArchive = Join-Path $dist ("MixMic-$version." + [Guid]::NewGuid().ToString('N') + '.tmp')
    $zip = [IO.Compression.ZipFile]::Open($tempArchive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $packageFiles) {
            $sourcePath = Join-Path $runtime $file
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $sourcePath, "MixMic/$file")
        }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($tempArchive)
    try {
        foreach ($file in $packageFiles) {
            $entry = $zip.GetEntry("MixMic/$file")
            if ($null -eq $entry -or $entry.Length -eq 0) { throw "Invalid package entry: MixMic/$file" }
        }
    } finally { $zip.Dispose() }
    Move-Item -LiteralPath $tempArchive -Destination $archive -Force
    $hash = Get-FileSha256 $archive
    Set-Content -LiteralPath ($archive + '.sha256') -Value "$hash  MixMic-$version.zip" -NoNewline
    Write-Host "Created $archive"
}
