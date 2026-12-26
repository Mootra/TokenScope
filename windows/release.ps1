[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [string]$Python = 'python.exe'
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($Work)
$repo=Split-Path -Parent $PSScriptRoot
$version=([xml](Get-Content -LiteralPath "$PSScriptRoot\TokenScope.Desktop.csproj" -Encoding utf8 -Raw)).Project.PropertyGroup.Version
$notes=Join-Path $repo "docs\releases\$version.md"
if (([xml](Get-Content -LiteralPath "$PSScriptRoot\cli\tokenscope.csproj" -Encoding utf8 -Raw)).Project.PropertyGroup.Version -ne $version) {
    throw 'CLI version does not match the desktop version.'
}
foreach ($name in 'app.js','install.ps1','cli\Program.cs'){
    if(!(Select-String -LiteralPath "$PSScriptRoot\$name" -SimpleMatch $version -Quiet -Encoding utf8)){
        throw "Version mismatch in $name"
    }
}
if(!(Select-String -LiteralPath $notes -SimpleMatch "TokenScope-$version-win-x64.zip" -Quiet -Encoding utf8)){
    throw 'The release notes do not name this Windows package.'
}
foreach ($name in 'README.md','README.en.md','CONTRIBUTING.md','CONTRIBUTING.en.md',
                   'docs\usage.md','docs\usage.en.md','docs\integrations.md','docs\integrations.en.md',
                   'docs\releasing.md','docs\releasing.en.md',"docs\releases\$version.md"){
    $file=Join-Path $repo $name
    $body=Get-Content -LiteralPath $file -Raw -Encoding utf8
    Write-Output $name
    [regex]::Matches($body,'(?m)^#{1,3} .+$') | ForEach-Object { Write-Output $_.Value }
    foreach($link in [regex]::Matches($body,'\]\(([^)\s#]+)(?:#[^)]*)?\)')){
        $url=$link.Groups[1].Value
        if($url -match '^https?://'){continue}
        if(!(Test-Path -LiteralPath (Join-Path (Split-Path $file -Parent) $url) -PathType Leaf)){
            throw "Broken local link in $name -> $url"
        }
    }
}
if((Test-Path -LiteralPath "$root\isolation") -or (Test-Path -LiteralPath "$root\package")){
    throw 'Use a new release directory so no files survive from earlier builds.'
}
& "$PSScriptRoot\verify-windows.ps1" -Work $root -Python $Python
& "$PSScriptRoot\package.ps1" -Work $root -Python $Python
foreach ($file in 'www\index.html','www\TokenScope.ico'){
    $tested=Get-FileHash -LiteralPath "$root\isolation\build-output\dist\$file"
    $shipped=Get-FileHash -LiteralPath "$root\package\files\$file"
    if ($tested.Hash -ne $shipped.Hash){throw "Untested UI file: $file"}
}
Write-Output "TokenScope $version release checks passed."
