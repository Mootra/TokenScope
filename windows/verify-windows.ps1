[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [string]$Python = 'python.exe',
    [switch]$Headless
)
$ErrorActionPreference='Stop'
$project = Join-Path ([IO.Path]::GetFullPath($Work)) 'isolation'
$src=Join-Path $project 'windows'
$built=Join-Path $project 'build-output'
[void][IO.Directory]::CreateDirectory("$src\cli")
$enc=[Text.UTF8Encoding]::new($false)
$testName='TokenScope.qatest.'+[guid]::NewGuid().ToString('N')+'.'
Get-ChildItem -LiteralPath $PSScriptRoot -File | Where-Object Extension -in '.cs','.js','.css','.csproj','.py','.ps1' | ForEach-Object {
    $s=Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw
    if($_.Extension -eq '.cs'){
        $s=$s.Replace('Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)','Path.Combine(AppContext.BaseDirectory,"test-home")').Replace('Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)','AppContext.BaseDirectory').Replace('Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)','Path.Combine(Db.Home,"Roaming")').Replace('"TokenScope.v1."','"'+$testName+'"')
        if($_.Name -eq 'Program.cs') { $s=$s.Replace('Db.Init();','Db.Init(); using(var settings=Db.Open()){settings.Set("wsl","false");}') }
    }
    [IO.File]::WriteAllText((Join-Path $src $_.Name),$s,$enc)
}
Copy-Item -LiteralPath "$PSScriptRoot\web" -Destination $src -Recurse -Force
Copy-Item -LiteralPath "$PSScriptRoot\cli\tokenscope.csproj","$PSScriptRoot\cli\Program.cs" -Destination "$src\cli" -Force
if(!(Select-String -LiteralPath "$src\Protocol.cs" -SimpleMatch $testName -Quiet -Encoding UTF8)) {throw 'Test pipe was not isolated'}
if(!(Select-String -LiteralPath "$src\Storage.cs" -SimpleMatch 'Path.Combine(AppContext.BaseDirectory, "TokenScope")' -Quiet -Encoding UTF8)){throw 'Test storage was not isolated'}
& "$src\build.ps1" -Work $built -Python $Python
$dist=Join-Path $built 'dist'
[void][IO.Directory]::CreateDirectory("$dist\test-home\Roaming")
[void][IO.Directory]::CreateDirectory("$dist\test-home\.codex\sessions\2026")
$today=[DateTimeOffset]::Now
$ages=0,0.13,0.39,0.86,1.1,1.35,2,2,2,2,3,3,4,4,4,5,6,6,6
[void][IO.Directory]::CreateDirectory("$dist\TokenScope")
$rates=foreach ($name in 'model-shared','model-1','model-2','model-3'){
    @{modelId=$name;inputCostPerMillion=2;outputCostPerMillion=8;cacheReadCostPerMillion=0.2;cacheCreationCostPerMillion=2}
}
[IO.File]::WriteAllText("$dist\TokenScope\prices.json",(ConvertTo-Json -InputObject $rates),$enc)
foreach($i in 1..10){
    $profile=if($i -eq 1){'.codex'}else{".codex-sample-$i"}
    $folder=Join-Path "$dist\test-home" "$profile\sessions\2026"
    [void][IO.Directory]::CreateDirectory($folder)
    $sample=@(
        @{type='session_meta';payload=@{id="test-$i";cwd="C:/Demo/Project $i"}}
        @{type='turn_context';payload=@{model="model-$($i%4)"}}
    )
    foreach($hour in 18..0){
        if($hour -eq 5){$sample+=@{type='turn_context';payload=@{model='model-shared'}}}
        $ts=$today.AddDays(-$ages[$hour]).ToUnixTimeMilliseconds()-$hour
        $sample+=@{type='event_msg';timestamp=$ts;payload=@{type='token_count';info=@{total_token_usage=@{total_tokens=($i*1000*(19-$hour))};last_token_usage=@{input_tokens=($i*110*(20-$hour));cached_input_tokens=($i*20);output_tokens=($hour*300)}}}}
    }
    [IO.File]::WriteAllLines("$folder\rollout-test-$i.jsonl",[string[]]($sample|ForEach-Object{ConvertTo-Json -InputObject $_ -Compress -Depth 9}),$enc)
}
[IO.File]::WriteAllText("$dist\isolated-test.txt",$testName,$enc)
& $Python -I -B -X utf8 "$PSScriptRoot\check.py" $dist --launch --readonly
if($LASTEXITCODE){throw 'CLI/MCP regression failed'}
if($Headless){return}
& $Python -I -B -X utf8 "$PSScriptRoot\window_check.py" $dist
if($LASTEXITCODE){throw 'Window regression failed'}
$smoke=$null
try {
    $smoke=Start-Process -FilePath "$dist\TokenScope.Desktop.exe" -WindowStyle Hidden -ArgumentList '--smoke' -PassThru
    if(!$smoke.WaitForExit(90000)){throw 'WebView2 test timeout'}
    $log=Get-Content -LiteralPath "$dist\smoke.log" -Tail 10 -Encoding utf8
    $log
    if($smoke.ExitCode -ne 0 -or $log[-1] -ne 'OK'){throw 'WebView2 checks failed'}
} finally {
    if($smoke -and !$smoke.HasExited){$smoke.Kill();$smoke.WaitForExit()}
}
