[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [string]$Python = 'python.exe'
)
$ErrorActionPreference='Stop'
$workRoot=[IO.Path]::GetFullPath($Work)
$repo=Split-Path -Parent $PSScriptRoot
$version=([xml](Get-Content -LiteralPath "$PSScriptRoot\TokenScope.Desktop.csproj" -Encoding utf8 -Raw)).Project.PropertyGroup.Version
$cli=([xml](Get-Content -LiteralPath "$PSScriptRoot\cli\tokenscope.csproj" -Encoding utf8 -Raw)).Project.PropertyGroup.Version
if ($version -ne $cli -or $version -notmatch '^\d+\.\d+\.\d+$'){throw 'Check the desktop and CLI versions.'}
$pack=Join-Path $workRoot 'package'
$stage=Join-Path $pack 'files'
if (Test-Path -LiteralPath $pack){throw 'Choose a fresh package directory.'}
[void][IO.Directory]::CreateDirectory($stage)
& "$PSScriptRoot\build.ps1" -Work "$pack\build" -Python $Python
$dist=Join-Path $pack 'build\dist'
$payload=Get-Content -LiteralPath "$PSScriptRoot\runtime-files.txt" -Encoding utf8
foreach ($name in $payload) {
    $target=Join-Path $stage $name
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    Copy-Item -LiteralPath (Join-Path $dist $name) -Destination $target
}
foreach ($name in 'catalog.ps1','install.ps1','runtime-files.txt') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $stage
}
Copy-Item -LiteralPath "$repo\LICENSE","$repo\THIRD_PARTY.md" -Destination $stage
[void][IO.Directory]::CreateDirectory("$stage\licenses")
foreach ($license in 'Microsoft.Data.Sqlite','SQLitePCLRaw','WebView2-LICENSE','WebView2-NOTICE','zstd','ZstdSharp'){
    Copy-Item -LiteralPath "$repo\licenses\$license.txt" -Destination "$stage\licenses"
}
Copy-Item -LiteralPath "$PSScriptRoot\web\elastic\NOTICE.txt" -Destination "$stage\licenses\Elastic-UI.txt"
$base="TokenScope-$version-win-x64.zip"
$zip=Join-Path $pack $base
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
$hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$pack\SHA256SUMS","$hash  $base"+[Environment]::NewLine,[Text.Encoding]::ASCII)
& $Python -I -B -X utf8 "$PSScriptRoot\check_package.py" $zip
if($LASTEXITCODE){throw 'Package validation failed'}
Get-Item -LiteralPath $zip,"$pack\SHA256SUMS" | Select-Object FullName,Length
