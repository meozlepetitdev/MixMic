$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$runtime=Join-Path $root 'out\MixMic\MixMic.exe'
$version=(Get-Item -LiteralPath $runtime).VersionInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Build a MixMic release first.' }
$dist=Join-Path $root 'dist'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead((Join-Path $dist "MixMic-$version.zip"))
try {
    # Pin Wrist Lab to the actual published binary even after test recompilation.
    $stream=$zip.GetEntry('MixMic/MixMic.exe').Open()
    try { $exeHash=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
} finally { $zip.Dispose() }
& (Join-Path $PSScriptRoot 'build-wrist-lab.ps1') -ReleaseHash $exeHash
$archive=Join-Path $dist "WristLab-$version.zip"
$package=Join-Path $dist ("WristLab-"+[Guid]::NewGuid().ToString('N')+'.tmp')
$out=[IO.Compression.ZipFile]::Open($package,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($name in 'WristLab.exe','Aide.md','LICENSE.txt') {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($out,(Join-Path $root "out\WristLab\$name"),"WristLab/$name")
    }
} finally { $out.Dispose() }
Move-Item -LiteralPath $package -Destination $archive -Force
$hash=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$archive.sha256" -Value "$hash  WristLab-$version.zip" -NoNewline -Encoding Ascii
Write-Host "Created $archive"
