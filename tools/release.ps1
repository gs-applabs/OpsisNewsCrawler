# Builds everything the installer packs and compiles it, then checks that nothing stale went in.
#   powershell -ExecutionPolicy Bypass -File tools\release.ps1
# Output: Output\OpsisNewsCrawler-Setup.exe and Output\OpsisNewsCrawler-Setup.exe.sha256
param([string]$Compiler, [switch]$RequireR7Intro)
$ErrorActionPreference = "Stop"
$r = Split-Path -Parent $PSScriptRoot
Set-Location $r

# Retry only explicit generated staging directories on transient filesystem failure.
function Remove-GeneratedStage([string]$Path) {
  $full = [IO.Path]::GetFullPath($Path)
  $output = [IO.Path]::GetFullPath((Join-Path $r 'Output'))
  $name = [IO.Path]::GetFileName($full)
  if ([IO.Path]::GetDirectoryName($full) -ne $output -or
      ($name -ne 'stage' -and $name -ne 'portable-stage' -and $name -notmatch '^portable-stage-[0-9a-f]{32}$')) {
    throw "Refusing unexpected generated stage: $full"
  }
  for ($attempt = 1; $attempt -le 6; $attempt++) {
    if (!(Test-Path -LiteralPath $full)) { return }
    $item = Get-Item -LiteralPath $full -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing staging reparse point: $full" }
    try {
      Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop
      if (!(Test-Path -LiteralPath $full)) { return }
    } catch {
      if ($attempt -eq 6) { throw }
      Write-Host "Generated stage cleanup retry $attempt (temporary filesystem failure)"
    }
    Start-Sleep -Milliseconds (250 * $attempt)
  }
  if (Test-Path -LiteralPath $full) { throw "Generated stage cleanup failed: $full" }
}

Get-Process OpsisNewsCrawler -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$r\*" } | Stop-Process -Force
Start-Sleep -Seconds 1

$r7Args = @()
if ($RequireR7Intro) { $r7Args += '-p:RequireR7Intro=true' }
dotnet build OpsisNewsCrawler.sln -c Release --nologo -v q @r7Args
if ($LASTEXITCODE -ne 0) { throw "build failed" }
# The payload is staged in Output\stage: a copy of the program that is running from bin\ (even an elevated one that cannot be stopped) never blocks a release.
$stage = "$r\Output\stage"
Remove-GeneratedStage $stage
dotnet publish src\OpsisNewsCrawler.App\OpsisNewsCrawler.App.csproj -c Release --no-build -o $stage --nologo -v q @r7Args
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
# Prevent an older .NET 10 executable from being included under the 0.28.0 name.
$runtimeConfig = "$stage\OpsisNewsCrawler.runtimeconfig.json"
if (-not (Test-Path $runtimeConfig)) { throw "Missing .NET runtimeconfig: $runtimeConfig" }
$runtimeJson = Get-Content $runtimeConfig -Raw | ConvertFrom-Json
$tfm = [string]$runtimeJson.runtimeOptions.tfm
$frameworks = @($runtimeJson.runtimeOptions.frameworks) + @($runtimeJson.runtimeOptions.framework)
$desktop = $frameworks | Where-Object { $_ -and $_.name -eq 'Microsoft.WindowsDesktop.App' } | Select-Object -First 1
if ($tfm -ne 'net11.0' -or -not $desktop -or -not ([string]$desktop.version).StartsWith('11.0.')) {
  throw "Refusing installer: expected net11.0 + WindowsDesktop 11.0 runtime, got TFM '$tfm' and desktop '$($desktop.version)'."
}
"installer runtime gate: $tfm / WindowsDesktop $($desktop.version)"

# The plugin folder is MIRRORED (stale files removed) from the build output; robocopy needs backslash paths.
$pluginSrc = "$r\src\OpsisNewsCrawler.OpsisPlugin\bin\Release\net11.0-windows10.0.19041.0"
$pluginDst = "$stage\plugins\Opsis - Desktop Customization"
robocopy $pluginSrc $pluginDst /MIR /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw "copying the plugin failed (robocopy $LASTEXITCODE)" }

# Guard: the app and every DLL of the plugin must have the same version as the app (this once shipped an old plugin).
$appVersion = (Get-Item "$stage\OpsisNewsCrawler.exe").VersionInfo.ProductVersion.Split('+')[0]
foreach ($name in "OpsisNewsCrawler.OpsisPlugin.dll", "OpsisNewsCrawler.Windows.dll", "OpsisNewsCrawler.Core.dll") {
  $v = (Get-Item "$pluginDst\$name").VersionInfo.ProductVersion.Split('+')[0]
  if ($v -ne $appVersion) { throw "$name is $v but the app is $appVersion - stale plugin payload" }
}
if (Get-ChildItem $pluginDst -Filter "*MotionDesk*" -ErrorAction SilentlyContinue) { throw "old MotionDesk-named files in the plugin payload - delete them" }
"payload version: $appVersion"

# Exact staged payload hashes distinguish same-version candidates (0.30.0).
$payloadHashes = [ordered]@{}
foreach ($name in @('OpsisNewsCrawler.exe','OpsisNewsCrawler.dll','OpsisNewsCrawler.Core.dll','OpsisNewsCrawler.Windows.dll')) {
  $payloadHashes[$name] = (Get-FileHash (Join-Path $stage $name) -Algorithm SHA256).Hash
}
# When R7 is present, bind the packaged assets to the original approved hashes.
$r7Expected = [ordered]@{
  'assets\intro\intro-r7.mp4' = 'C005B024A5DD52FBC89A6676790E9F5FB910A6DFDE9FE838CF709634A57B458E'
  'assets\intro\poster-r7.png' = 'D1CAFCCA5F33D03C860A753933E1221E4DABF6C44B1E6ECF8A02E06A33F175B3'
}
$r7Staged = @($r7Expected.Keys | Where-Object { Test-Path -LiteralPath (Join-Path $stage $_) })
if ($RequireR7Intro -or $r7Staged.Count -gt 0) {
  foreach ($name in $r7Expected.Keys) {
    $file = Join-Path $stage $name
    if (!(Test-Path -LiteralPath $file)) { throw "Missing R7 packaged asset: $name" }
    $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    if ($actual -ne $r7Expected[$name]) { throw "Wrong R7 packaged asset: $name" }
    $payloadHashes[$name] = $actual
  }
}
$payloadHashes | ConvertTo-Json | Set-Content -LiteralPath "$r\Output\payload-hashes.json" -Encoding utf8

# P0: the plugin must ship the single host-canonical ABI DLL, not a separately compiled same-version assembly.
$canonicalContract = "$r\libs\OpsisNewsCrawler.Plugin.Abstractions.dll"
$shippedContract = "$pluginDst\OpsisNewsCrawler.Plugin.Abstractions.dll"
if (-not (Test-Path $canonicalContract)) { throw 'Missing canonical Opsis 2.8 ABI DLL' }
if ((Get-FileHash $canonicalContract -Algorithm SHA256).Hash -ne (Get-FileHash $shippedContract -Algorithm SHA256).Hash) {
  throw 'Plugin payload has a different ABI contract DLL from the pinned Opsis 2.8 source. Do not package.'
}
# Guard: the plugin contract keeps the assembly version of the copy that Opsis has loaded (otherwise the plugin cannot bind to it).
$contract = [Reflection.AssemblyName]::GetAssemblyName("$pluginDst\OpsisNewsCrawler.Plugin.Abstractions.dll").Version
# The Opsis project folder is a sibling of this one (currently still named MotionDeskStudio on disk; "Opsis" is tried first).
$opsisCopy = @("$r\..\Opsis\lib", "$r\..\Opsis\libs", "$r\..\MotionDeskStudio\libs") | ForEach-Object { Join-Path $_ "OpsisNewsCrawler.Plugin.Abstractions.dll" } | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($opsisCopy) {
  $opsisVersion = [Reflection.AssemblyName]::GetAssemblyName($opsisCopy).Version
  if ($contract -ne $opsisVersion) { throw "plugin contract is $contract but the copy in Opsis\libs is $opsisVersion" }
  $contractHash = (Get-FileHash "$pluginDst\OpsisNewsCrawler.Plugin.Abstractions.dll" -Algorithm SHA256).Hash
  $opsisHash = (Get-FileHash $opsisCopy -Algorithm SHA256).Hash
  if ($contractHash -ne $opsisHash) {
    throw 'Opsis and Crawler have different contract binaries even though their AssemblyVersion matches. Use a coordinated Opsis 2.8 + Crawler + Chronikologio rollout.'
  }
}
"contract version: $contract"
# OPSIS 3.0+ shares Opsis.UI from its default AssemblyLoadContext. The plugin
# must ship the exact DLL to avoid an older UI implementation at runtime.
$ui = "$pluginDst\Opsis.UI.dll"
if (-not (Test-Path $ui)) { throw "Missing Opsis.UI.dll in plugin payload" }
$uiAssembly = [Reflection.AssemblyName]::GetAssemblyName($ui).Version.ToString()
$uiVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($ui).FileVersion
if ($uiAssembly -ne '0.1.0.0' -or $uiVersion -ne '0.7.0.0') {
  throw "Opsis.UI mismatch: AssemblyVersion=$uiAssembly, FileVersion=$uiVersion (expected 0.1.0.0 / 0.7.0.0)"
}
$canonicalUi = "$r\libs\Opsis.UI.dll"
$certifiedUiHash = '84FA9CB89627AF87C28F467403C48F24EC43DB8C8D0ACA319652470B4F914737'
if (!(Test-Path $canonicalUi) -or (Get-FileHash $canonicalUi -Algorithm SHA256).Hash -ne $certifiedUiHash -or (Get-FileHash $ui -Algorithm SHA256).Hash -ne $certifiedUiHash) {
  throw 'Packaged Opsis.UI is not the pinned unified public development 0.7.0 binary.'
}
$opsisUi = @("$r\..\Opsis\lib\Opsis.UI.dll", "$r\..\Opsis\libs\Opsis.UI.dll") | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($opsisUi) {
  $expectedHash = (Get-FileHash $opsisUi -Algorithm SHA256).Hash
  $actualHash = (Get-FileHash $ui -Algorithm SHA256).Hash
  if ($expectedHash -ne $actualHash) { throw 'Opsis.UI.dll differs from the sibling OPSIS 3.0+ host - stage a matching DLL before packaging.' }
}
"Opsis.UI: $uiAssembly / file $uiVersion"

# Any installed Inno Setup (5, 6, 7...): the newest real install folder wins (the ISCC.exe on the PATH is, on a CI runner, a shim of an older version); the PATH is the last resort.
$iscc = @("$env:LOCALAPPDATA\Programs", $env:ProgramFiles, ${env:ProgramFiles(x86)}) |
  Where-Object { $_ -and (Test-Path $_) } |
  ForEach-Object { Get-ChildItem $_ -Directory -Filter "Inno Setup*" -ErrorAction SilentlyContinue } |
  Sort-Object Name -Descending |
  ForEach-Object { Join-Path $_.FullName "ISCC.exe" } |
  Where-Object { Test-Path $_ } |
  Select-Object -First 1
if ($Compiler) { $iscc = (Resolve-Path -LiteralPath $Compiler).Path }
if (-not $iscc) { $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
if (-not $iscc) { throw "Inno Setup (ISCC.exe) not found - install it from https://jrsoftware.org/isdl.php" }
"Inno Setup: $iscc"
& $iscc "/DBinDir=Output\stage" "$r\OpsisNewsCrawler.iss" | Select-String "Error|Successful"
if ($LASTEXITCODE -ne 0) { throw "installer compile failed" }

$h = (Get-FileHash "$r\Output\OpsisNewsCrawler-Setup.exe" -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText("$r\Output\OpsisNewsCrawler-Setup.exe.sha256", "$h  OpsisNewsCrawler-Setup.exe`n")
"setup: $r\Output\OpsisNewsCrawler-Setup.exe  sha256 $h"

# Portable zip: the same files as the installer's program folder without the Opsis plugin copy (needs the .NET 11 Desktop Runtime).
$ver = (Get-Item "$stage\OpsisNewsCrawler.exe").VersionInfo.ProductVersion.Split('+')[0]
$portable = "$r\Output\OpsisNewsCrawler-$ver-portable.zip"
if (Test-Path $portable) { Remove-Item $portable -Force }
# Unique scratch directory prevents a failed earlier build contaminating this archive.
Remove-GeneratedStage (Join-Path $r 'Output\portable-stage')
$scratch = Join-Path $r ('Output\portable-stage-' + [guid]::NewGuid().ToString('N'))
$tmp = Join-Path $scratch "OpsisNewsCrawler-$ver"
try {
  robocopy $stage $tmp /E /XD plugins /NFL /NDL /NJH /NJS /R:2 /W:1 | Out-Null
  if ($LASTEXITCODE -ge 8) { throw "Portable staging failed (robocopy $LASTEXITCODE)" }
  Compress-Archive -LiteralPath $tmp -DestinationPath $portable -ErrorAction Stop
  $zip = [IO.Compression.ZipFile]::OpenRead($portable)
  try {
    $expected = "OpsisNewsCrawler-$ver/OpsisNewsCrawler.exe"
    if (!($zip.Entries | Where-Object { $_.FullName.Replace('\','/') -eq $expected } | Select-Object -First 1)) {
      throw 'Portable archive is missing the executable'
    }
  } finally { $zip.Dispose() }
} finally {
  Remove-GeneratedStage $scratch
}
$ph = (Get-FileHash $portable -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText("$portable.sha256", "$ph  OpsisNewsCrawler-$ver-portable.zip`n")

# Build the host-owned plugin asset from the exact already validated staged DLLs.
$pluginZip = Join-Path $r 'Output\NewsCrawler-Plugin.zip'
& "$PSScriptRoot\package-plugin.ps1" -PluginFolder $pluginDst -OutputZip $pluginZip

# Everything to publish, in one folder (release\<version>-assets): installer, portable zip, plugin ZIP, their checksums, release notes (el + en).
$assets = "$r\release\$ver-assets"
if (Test-Path $assets) { Remove-Item $assets -Recurse -Force }
New-Item -ItemType Directory -Force $assets | Out-Null
Copy-Item "$r\Output\OpsisNewsCrawler-Setup.exe", "$r\Output\OpsisNewsCrawler-Setup.exe.sha256", $portable, "$portable.sha256", $pluginZip, "$pluginZip.sha256" $assets
# Ship the explicit rollback helper; it never runs silently during setup.
Copy-Item "$r\tools\restore-opsis-crawler.ps1" "$assets\OpsisNewsCrawler-$ver-rollback.ps1"
$rollbackHash = (Get-FileHash "$assets\OpsisNewsCrawler-$ver-rollback.ps1" -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$assets\OpsisNewsCrawler-$ver-rollback.ps1.sha256", "$rollbackHash  OpsisNewsCrawler-$ver-rollback.ps1" + [Environment]::NewLine)

# Additional unambiguous name for this .NET 11 candidate. Preserve canonical E2E filename.
$net11Setup = "$assets\OpsisNewsCrawler-$ver-NET11-Setup.exe"
Copy-Item "$assets\OpsisNewsCrawler-Setup.exe" $net11Setup
[IO.File]::WriteAllText("$net11Setup.sha256", "$h  OpsisNewsCrawler-$ver-NET11-Setup.exe`n")
$notes = "$r\docs\releases\RELEASE-$ver.md"
if (Test-Path $notes) { Copy-Item $notes "$assets\RELEASE-NOTES.md" } else { "note: $notes is missing - write the release notes before publishing" }
if (Test-Path "$assets\RELEASE-NOTES.md") {
  Add-Content "$assets\RELEASE-NOTES.md" ("`r`n## SHA-256`r`n`r`n```````r`n$h  OpsisNewsCrawler-Setup.exe`r`n$ph  OpsisNewsCrawler-$ver-portable.zip`r`n```````r`n")
}
"assets: $assets"

# Only after successful package creation: keep the newest generated release artifacts.
# The cleanup helper has strict path and name checks; no source/backups or GitHub releases are touched.
& "$PSScriptRoot\prune-generated-releases.ps1" -Root $r -KeepVersion $ver -Apply

# Best effort: bring bin\ (what the Run-...bat starts) up to date too; files in use are skipped.
robocopy $stage "$r\bin" /MIR /NFL /NDL /NJH /NJS /R:1 /W:1 | Out-Null
if ($LASTEXITCODE -ge 8) { "note: bin\ could not be refreshed completely (program running?) - the installer is fine" }
$global:LASTEXITCODE = 0
