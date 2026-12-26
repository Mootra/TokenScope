[CmdletBinding()]
param(
    [string]$Dist = $PSScriptRoot,
    [switch]$UseLocalCatalog
)
$ErrorActionPreference = 'Stop'
$src = (Get-Item -LiteralPath $Dist).FullName
$dest = Join-Path $env:LOCALAPPDATA 'Programs\TokenScope'
$homeDir = Join-Path $env:LOCALAPPDATA 'TokenScope'
$entry = Join-Path $dest 'TokenScope.Desktop.exe'
$cli = Join-Path $dest 'tokenscope.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'TokenScope.lnk'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$command = '"' + $entry + '" --background'
$current = (Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue).TokenScope
if ($current -and $current -ne $command) { throw 'Another startup item uses the TokenScope name.' }
if ((Test-Path -LiteralPath $dest) -and !(Test-Path -LiteralPath "$dest\TokenScope.install")) { throw 'Destination already exists without a TokenScope install marker.' }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
if ($link.TargetPath -and $link.TargetPath -ne $entry) { throw 'Another Start menu shortcut uses the TokenScope name.' }
if (Get-Process -Name TokenScope.Desktop -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $entry }) {
    throw 'Use Exit in the TokenScope tray menu before upgrading.'
}
$files = Get-Content -LiteralPath "$PSScriptRoot\runtime-files.txt" -Encoding utf8
foreach ($name in $files) {
    if (!(Test-Path -LiteralPath (Join-Path $src $name) -PathType Leaf)) { throw "Missing file $name" }
}
[void][IO.Directory]::CreateDirectory($dest)
[void][IO.Directory]::CreateDirectory($homeDir)
[void][IO.Directory]::CreateDirectory((Join-Path $dest 'www'))
[IO.File]::WriteAllText("$dest\TokenScope.install",'TokenScope Windows x64 0.4.0')
foreach ($name in $files) {
    $target=Join-Path $dest $name
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    Copy-Item -LiteralPath (Join-Path $src $name) -Destination $target -Force
}
if(Test-Path -LiteralPath "$src\licenses"){
    Copy-Item -LiteralPath "$src\licenses" -Destination $dest -Recurse -Force
    Copy-Item -LiteralPath "$src\LICENSE","$src\THIRD_PARTY.md" -Destination $dest -Force
}
if ($UseLocalCatalog) { & "$PSScriptRoot\catalog.ps1" }
$utf8 = [Text.UTF8Encoding]::new($false)
$config = @{mcpServers=@{tokenscope=@{command=$cli;args=@('mcp')}}} | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText("$dest\TokenScope.mcp.json",$config,$utf8)
$link.TargetPath = $entry
$link.WindowStyle = 1
$link.Arguments = ''
$link.WorkingDirectory = $dest
$link.IconLocation = "$entry,0"
$link.Description = 'TokenScope'
$link.Save()
if (!(Test-Path -LiteralPath $key)) { [void](New-Item -Path $key -Force) }
[void](New-ItemProperty -LiteralPath $key -Name TokenScope -Value $command -PropertyType String -Force)
if ((Get-ItemPropertyValue -LiteralPath $key -Name TokenScope) -ne $command) { throw 'Startup entry did not persist.' }
Start-Process -FilePath $entry -ArgumentList '--background' -WorkingDirectory $dest -WindowStyle Hidden -PassThru |
    Select-Object Id,ProcessName,Path
