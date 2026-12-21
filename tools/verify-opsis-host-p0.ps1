# Read-only compatibility preflight for the Spectrum 3.6.0.3800 / UI 0.7.0 candidate, or explicit legacy 2.8.x / UI 0.6.1.
# Usage: pwsh ./tools/verify-opsis-host-p0.ps1 -HostFolder 'C:\Program Files\Opsis' -PluginFolder 'C:\...\Opsis - Desktop Customization'
[CmdletBinding()]
param(
  [Parameter(Mandatory=$true)][string]$HostFolder,
  [Parameter(Mandatory=$true)][string]$PluginFolder,
  [string]$ChronikologioFolder,
  [switch]$Legacy28
)
$ErrorActionPreference = 'Stop'
function ManagedVersion([string]$path) {
  if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing binary: $path" }
  return [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path -LiteralPath $path).Path).Version.ToString()
}
function Sha([string]$path) {
  if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing binary: $path" }
  return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
$hostExe = Join-Path $HostFolder 'Opsis.exe'
if (!(Test-Path -LiteralPath $hostExe -PathType Leaf)) { throw "Missing Opsis host executable: $hostExe" }
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $hostExe).Path).ProductVersion
$fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $hostExe).Path).FileVersion
$expectedUi = if ($Legacy28) { '0.6.1.0' } else { '0.7.0.0' }
$expectedUiHash = if ($Legacy28) { '73348D684F16F508402CD488F56E71F5779A9E33E325A2518B7924D647231095' } else { '84FA9CB89627AF87C28F467403C48F24EC43DB8C8D0ACA319652470B4F914737' }
if ($Legacy28) {
  if (!$version -or !$version.StartsWith('2.8.')) { throw "Expected Opsis 2.8.x; found $version" }
} elseif ($fileVersion -ne '3.6.0.3800') { throw "Expected Spectrum 3.6.0.3800; found $fileVersion" }
function HostDll([string]$name) {
  foreach ($folder in @($HostFolder, (Join-Path $HostFolder 'lib'), (Join-Path $HostFolder 'libs'))) {
    $candidate = Join-Path $folder $name
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
  }
  throw "Opsis host DLL missing from root/lib/libs: $name"
}
$hostContract = HostDll 'OpsisNewsCrawler.Plugin.Abstractions.dll'
$hostUi = HostDll 'Opsis.UI.dll'
$pluginDll = Join-Path $PluginFolder 'OpsisNewsCrawler.OpsisPlugin.dll'
$pluginContract = Join-Path $PluginFolder 'OpsisNewsCrawler.Plugin.Abstractions.dll'
$pluginUi = Join-Path $PluginFolder 'Opsis.UI.dll'
if ((ManagedVersion $hostContract) -ne '1.0.0.0' -or (ManagedVersion $pluginContract) -ne '1.0.0.0' -or (ManagedVersion $pluginDll) -ne '1.0.0.0') {
  throw 'Opsis / Crawler plugin contract ABI mismatch: expected 1.0.0.0.'
}
if ((Sha $hostContract) -ne (Sha $pluginContract)) {
  throw 'The host and Crawler contract binaries have different hashes; do not activate this plugin.'
}
if ((ManagedVersion $hostUi) -ne '0.1.0.0' -or (ManagedVersion $pluginUi) -ne '0.1.0.0') {
  throw 'Opsis.UI AssemblyVersion mismatch (expected 0.1.0.0).'
}
if ((Sha $hostUi) -ne (Sha $pluginUi)) {
  throw 'The host and Crawler Opsis.UI binaries have different hashes.'
}
$uiFileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $hostUi).Path).FileVersion
if ($uiFileVersion -ne $expectedUi -or (Sha $hostUi) -ne $expectedUiHash) {
  throw "Wrong exact Opsis.UI candidate: $uiFileVersion / $(Sha $hostUi)"
}
if ($ChronikologioFolder) {
  $chronContract = Join-Path $ChronikologioFolder 'OpsisNewsCrawler.Plugin.Abstractions.dll'
  if ((ManagedVersion $chronContract) -ne '1.0.0.0' -or (Sha $hostContract) -ne (Sha $chronContract)) {
    throw 'Chronikologio shared contract is not byte-identical with Opsis/Crawler.'
  }
  $chronUi = Join-Path $ChronikologioFolder 'Opsis.UI.dll'
  if ((ManagedVersion $chronUi) -ne '0.1.0.0' -or (Sha $chronUi) -ne $expectedUiHash) {
    throw 'Chronikologio shared UI is not byte-identical with the selected host candidate.'
  }
}
# No registry reads or writes, no installation, no process start or system changes.
[pscustomobject]@{
  Outcome = 'PASS'
  OpsisHost = $version
  PluginContractAssembly = '1.0.0.0'
  OpsisUIFile = $uiFileVersion
  ContractSha256 = (Sha $hostContract)
  UiSha256 = (Sha $hostUi)
  ChronikologioChecked = [bool]$ChronikologioFolder
} | Format-List
