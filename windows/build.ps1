[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [string]$Python = 'python.exe'
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$root = [IO.Path]::GetFullPath($Work)
[void][IO.Directory]::CreateDirectory($root)
$Python = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
& $Python -I -B -X utf8 (Join-Path $PSScriptRoot assets.py) "$root\www"
if ($LASTEXITCODE) { throw 'Asset build failed' }
if (Get-Command node.exe -ErrorAction SilentlyContinue) {
    & node.exe -e "const s=require('fs').readFileSync(process.argv[1],'utf8');new Function(s.split('<script>')[1].split('</script>')[0]);" "$root\www\index.html"
    if ($LASTEXITCODE) { throw 'JavaScript syntax check failed' }
}
foreach ($project in 'TokenScope.Desktop.csproj','cli\tokenscope.csproj') {
    & dotnet publish (Join-Path $PSScriptRoot $project) -c Release --artifacts-path "$root\build" --self-contained false "-p:WebRoot=$root\www" -p:DebugType=None -p:DebugSymbols=false -o "$root\dist" --nologo
    if ($LASTEXITCODE) { throw "Publish failed for $project" }
}
