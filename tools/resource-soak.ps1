param(
    [ValidateRange(1,240)][int]$Minutes = 3,
    [ValidateSet('Low','Balanced','High')][string]$Tier = 'Low',
    [ValidateSet('Active','Idle')][string]$Scenario = 'Active',
    [Parameter(Mandatory=$true)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Use this probe on an isolated GitHub Windows runner only.' }
$exe = Get-ChildItem src/OpsisNewsCrawler.App/bin/Release -Filter OpsisNewsCrawler.exe -Recurse | Select-Object -First 1
if (!$exe) { throw 'Build the application first.' }
New-Item -ItemType Directory -Force $Out | Out-Null
$root = Join-Path $env:RUNNER_TEMP ('crawler-soak-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $root | Out-Null
$cfg = Join-Path $root 'config.json'
$stem = if ($Scenario -eq 'Idle') { "$Tier-idle" } else { $Tier }
$csv = Join-Path $Out "$stem.csv"
$settings = @{
    Language='en'; Position='TaskbarIntegrated'; WelcomeDisabled=$true
    CheckForUpdates=$false; HistoryFromYahoo=$false; ArchiveNews=$false
    NewsRefreshSeconds=30; QuoteRefreshSeconds=60; PauseOnOtherWindow=$false
    BarsEnabled=$true; ShowIcons=$true; BreakingEnabled=$true; WeatherAlertsEnabled=$false
    MainContent='News'; MainSlotA='news'; MainSlotB='stocks'
}
if ($Scenario -eq 'Idle') {
    $settings.BarsEnabled = $false
    $settings.SecondBarEnabled = $false
    $settings.MiniWeatherEnabled = $false
    $settings.WeatherInIcon = $false
    $settings.HazardInIcon = $false
    $settings.BreakingEnabled = $false
    $settings.PriceAlerts = @()
}
$settings | ConvertTo-Json | Set-Content -LiteralPath $cfg -Encoding utf8
$env:OPSISNEWSCRAWLER_DATA = $root
$env:OPSISNEWSCRAWLER_FORCE_TIER = $Tier
$seconds = $Minutes * 60
$stdout = Join-Path $root 'probe-stdout.txt'
$stderr = Join-Path $root 'probe-stderr.txt'
$p = Start-Process -RedirectStandardOutput $stdout -RedirectStandardError $stderr -FilePath $exe.FullName -ArgumentList '--config',"`"$cfg`"",'--resource-soak',"`"$csv`"","$seconds" -PassThru
try {
    if (!$p.WaitForExit(($seconds + 90) * 1000)) { $p.Kill(); throw 'Resource probe timed out' }
    if ($p.ExitCode -ne 0) {
        # Capture bounded crash evidence instead of only the generic CLR exit code.
        $diagnostic = @("Resource probe exit code: $($p.ExitCode)")
        foreach ($file in @($stderr, $stdout)) {
            if (!(Test-Path -LiteralPath $file)) { continue }
            $raw = Get-Content -LiteralPath $file -Tail 80 | Out-String
            foreach ($privatePath in @($root,$env:GITHUB_WORKSPACE,$env:RUNNER_TEMP,$env:USERPROFILE)) {
                if ($privatePath) { $raw = $raw.Replace($privatePath,'<runner-path>',[StringComparison]::OrdinalIgnoreCase) }
            }
            if ($raw.Length -gt 16000) { $raw = $raw.Substring($raw.Length - 16000) }
            $diagnostic += ([IO.Path]::GetFileName($file) + ':')
            $diagnostic += $raw
        }
        $diagnostic | Set-Content -LiteralPath (Join-Path $Out "$stem-crash.txt")
        $diagnostic | Write-Host
        throw "Resource probe exited $($p.ExitCode)"
    }
    $rows = @(Import-Csv -LiteralPath $csv)
    if ($rows.Count -lt [math]::Floor($seconds / 5 * .7)) { throw 'Insufficient resource samples' }
    $last = $rows[-1]
    if ([double]$last.elapsed_seconds -lt $seconds) { throw 'Probe stopped early' }
    $steady = @($rows | Where-Object { [double]$_.elapsed_seconds -ge [Math]::Min(60, $seconds / 2) })
    if ($steady.Count -lt 2) { throw 'No steady-state samples' }
    $first = $steady[0]
    $privateDelta = ([long]$last.private_bytes - [long]$first.private_bytes) / 1MB
    $gdiDelta = [int]$last.gdi_handles - [int]$first.gdi_handles
    $cpuMean = ($steady | ForEach-Object { [double]$_.cpu_percent_all_cores } | Measure-Object -Average).Average
    $writeMiB = ([long]$last.file_payload_bytes - [long]$first.file_payload_bytes) / 1MB
    $peakPrivate = ($steady | ForEach-Object { [long]$_.private_bytes } | Measure-Object -Maximum).Maximum / 1MB
    $peakWorking = ($steady | ForEach-Object { [long]$_.working_set_bytes } | Measure-Object -Maximum).Maximum / 1MB
    $peakManaged = ($steady | ForEach-Object { [long]$_.managed_bytes } | Measure-Object -Maximum).Maximum / 1MB
    $peakGdi = ($steady | ForEach-Object { [int]$_.gdi_handles } | Measure-Object -Maximum).Maximum
    $peakHandles = ($steady | ForEach-Object { [int]$_.handles } | Measure-Object -Maximum).Maximum
    # Compare medians of first/last 20% of the steady samples, independent of endpoint noise.
    $window = [Math]::Max(1, [int][Math]::Floor($steady.Count / 5))
    function Get-MedianPrivate($samples) {
        $values = @($samples | ForEach-Object { [long]$_.private_bytes } | Sort-Object)
        $middle = [int][Math]::Floor($values.Count / 2)
        if ($values.Count % 2 -eq 1) { return [double]$values[$middle] }
        return ([double]$values[$middle - 1] + [double]$values[$middle]) / 2
    }
    $early = Get-MedianPrivate ($steady | Select-Object -First $window)
    $late = Get-MedianPrivate ($steady | Select-Object -Last $window)
    $medianDelta = ($late - $early) / 1MB
    $startupPath = [IO.Path]::ChangeExtension($csv, '.startup.json')
    $startup = if (Test-Path -LiteralPath $startupPath) { Get-Content -Raw -LiteralPath $startupPath | ConvertFrom-Json } else { $null }
    $summary = @(
        "Tier: $Tier; scenario: $Scenario; requested minutes: $Minutes; samples: $($rows.Count)"
        "Steady-state CPU mean (% of all logical cores): $([math]::Round($cpuMean,2))"
        "Private memory change (MiB): $([math]::Round($privateDelta,2))"
        "Private memory early/late median change (MiB): $([math]::Round($medianDelta,2)); window samples: $window"
        "Steady peaks (MiB): private $([math]::Round($peakPrivate,2)); working set $([math]::Round($peakWorking,2)); managed $([math]::Round($peakManaged,2))"
        "GDI handle change: $gdiDelta; peak GDI: $peakGdi; peak total handles: $peakHandles"
        "SafeFile committed writes: $([long]$last.file_writes - [long]$first.file_writes)"
        "SafeFile committed payload (MiB): $([math]::Round($writeMiB,3))"
        "RSS bytes: $($last.rss_bytes); rendered frames: $($last.frames)"
        'Logical payload is not physical NAND writes. Live provider availability and desktop compositor differ by runner.'
    )
    if ($null -ne $startup) {
        $summary += "Standalone Main-to-initialized (ms): $([math]::Round($startup.initialization_ms,2))"
        if ($null -ne $startup.first_ui_idle_ms) {
            $summary += "Standalone Main-to-first UI idle (ms): $([math]::Round($startup.first_ui_idle_ms,2))"
        } else { $summary += 'First UI idle not observed; startup metric incomplete.' }
    }
    $summary | Tee-Object -FilePath (Join-Path $Out "$stem-summary.txt")
    if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY }
    # Broad runaway guards, not claimed desktop performance targets.
    if ($privateDelta -gt 256 -or $gdiDelta -gt 200) { throw 'Resource growth exceeds smoke guard' }
    if ($Scenario -eq 'Idle') {
        $unexpected = @($rows | Where-Object {
            [int]$_.active_services -ne 0 -or [int]$_.refresh_timers_active -ne 0 -or
            [int]$_.updates_active -ne 0 -or [int]$_.market_initialized -ne 0 -or
            [int]$_.refresh_jobs -ne 0 -or [long]$_.rss_bytes -ne 0 -or [long]$_.bar_visible -ne 0
        })
        if ($unexpected.Count -gt 0) { throw "Idle demand guard failed in $($unexpected.Count) samples" }
        if ([long]$last.frames -ne [long]$first.frames) { throw 'Hidden ticker continued rendering in idle' }
        'Idle demand guard passed: no optional services, refresh jobs, RSS bytes, visible bar or market history.' | Tee-Object -FilePath (Join-Path $Out "$stem-summary.txt") -Append
    } elseif ([long]$last.frames -le 0) { throw 'Ticker did not render frames' }
} finally {
    if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }
    $p.Dispose()
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
