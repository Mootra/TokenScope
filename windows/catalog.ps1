# One-time import of public rate fields and archived rollout filenames. No database access.
$ErrorActionPreference = 'Stop'
$destination = Join-Path $env:LOCALAPPDATA 'TokenScope'
[void][IO.Directory]::CreateDirectory($destination)
$utf8 = [Text.UTF8Encoding]::new($false)
$catalog = Join-Path $HOME '.cc-switch\model-pricing.json'
$rates = Join-Path $destination 'prices.json'
if ((Test-Path -LiteralPath $catalog) -and !(Test-Path -LiteralPath $rates)) {
    $models = (Get-Content -LiteralPath $catalog -Raw -Encoding utf8 | ConvertFrom-Json).models
    $export = @($models | Select-Object modelId,inputCostPerMillion,outputCostPerMillion,cacheReadCostPerMillion,cacheCreationCostPerMillion)
    [IO.File]::WriteAllText($rates,(ConvertTo-Json -InputObject $export -Depth 3),$utf8)
}
$inventory = Join-Path $HOME '.cc-switch\agent-discovery\codex-windows-mirrors.json'
$names = Join-Path $destination 'windows-rollouts.txt'
if ((Test-Path -LiteralPath $inventory) -and !(Test-Path -LiteralPath $names)) {
    $rollouts = (Get-Content -LiteralPath $inventory -Raw -Encoding utf8 | ConvertFrom-Json).rollout_names
    $missing = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($item in $rollouts) {
        if ($item -match '^rollout-[a-z0-9_-]+\.jsonl(\.zst)?$') { [void]$missing.Add(($item -replace '\.zst$','')) }
    }
    foreach ($part in 'sessions','archived_sessions') {
        $path = Join-Path $HOME ".codex\$part"
        if (Test-Path -LiteralPath $path) {
            Get-ChildItem -LiteralPath $path -Recurse -File -Filter 'rollout*.jsonl*' |
                Where-Object { $_.FullName -notmatch '\\cc-switch-bridge-' } |
                ForEach-Object { [void]$missing.Remove(($_.Name -replace '\.zst$','')) }
        }
    }
    [IO.File]::WriteAllLines($names,[string[]]@($missing),$utf8)
}
