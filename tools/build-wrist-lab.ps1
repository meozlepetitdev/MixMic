param([switch]$Tests,[string]$ReleaseHash)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $root 'build-tools\roslyn-5.12.0\package\tasks\net472\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Roslyn 5.12 missing. Run build.cmd once to fetch the pinned compiler.' }
$dir=Join-Path $root 'out\WristLab'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$options=@('/nologo','/langversion:14','/optimize+','/platform:x64','/utf8output',
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.IO.Compression.dll','/reference:System.Web.Extensions.dll',
    (Join-Path $root 'src\MixMic\LocalNoticeSocket.cs'),
    (Join-Path $root 'src\MixMic\NoticeRelay.cs'),
    (Join-Path $root 'src\MixMic\VrChatLog.cs'),
    ('/win32icon:'+(Join-Path $root 'src\app.ico')),
    (Join-Path $root 'dev\fixtures\DemoSleeves.cs'))
$options+=Get-ChildItem (Join-Path $root 'dev\WristLab') -Filter '*.cs' -File | ForEach-Object FullName
$localExe=Join-Path $root 'out\MixMic\MixMic.exe'
$framework='C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.1'
if(!(Test-Path $framework)){$framework='C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'}
$options+=@((Join-Path $root 'src\MixMic\FriendExport.cs'),('/reference:'+(Join-Path $framework 'Microsoft.VisualBasic.dll')))
if (Test-Path -LiteralPath $localExe) {
    $stamp=Join-Path $root 'out\WristLab.default'
    if (!$ReleaseHash) { $ReleaseHash=(Get-FileHash -LiteralPath $localExe -Algorithm SHA256).Hash }
    if ($ReleaseHash -notmatch '^[A-F0-9]{64}$') { throw 'Invalid MixMic hash' }
    Set-Content -LiteralPath $stamp -Encoding Ascii -Value $ReleaseHash
    $options+=('/resource:'+$stamp+',LocalBuild')
}
if ($Tests) {
    $file=Join-Path $root 'out\WristLabTests.exe'
    & $compiler @options /define:LAB_TEST /target:exe /main:WristLab.LabTests ("/out:"+$file) (Join-Path $root 'tests\WristLabTests.cs')
} else {
    $file=Join-Path $dir 'WristLab.exe'
    & $compiler @options /target:winexe /main:WristLab.Program ("/out:"+$file)
}
if ($LASTEXITCODE -ne 0) { throw 'Wrist Lab compilation failed' }
if (!$Tests) {
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $dir 'LICENSE.txt') -Force
    Copy-Item -LiteralPath (Join-Path $root 'docs\WRIST-LAB.md') -Destination (Join-Path $dir 'Aide.md') -Force
}
Write-Host "Built $file"
