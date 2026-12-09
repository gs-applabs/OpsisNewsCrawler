# Windows PowerShell 5.1 compatible. Called by the existing release script and ABI workflow.
param(
    [Parameter(Mandatory=$true)][string]$PluginFolder,
    [Parameter(Mandatory=$true)][string]$OutputZip
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path -LiteralPath $PluginFolder).Path.TrimEnd('\','/')
$out = [IO.Path]::GetFullPath($OutputZip)
if ([IO.Path]::GetFileName($out) -cne 'NewsCrawler-Plugin.zip' -or
    $out.StartsWith($root + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Unexpected plugin package destination'
}
if ((Get-Item -LiteralPath $root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked package root' }
$required = @('OpsisNewsCrawler.OpsisPlugin.dll','OpsisNewsCrawler.Core.dll','OpsisNewsCrawler.Windows.dll',
  'OpsisNewsCrawler.Plugin.Abstractions.dll','Opsis.UI.dll','opsis-permissions.json')
foreach ($name in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf)) { throw "Missing $name" }
}
$entry = Join-Path $root 'OpsisNewsCrawler.OpsisPlugin.dll'
$version = (Get-Item -LiteralPath $entry).VersionInfo.ProductVersion.Split('+')[0]
if ($version -notmatch '^\d+\.\d+\.\d+(?:\.\d+)?$' -or
    [Reflection.AssemblyName]::GetAssemblyName($entry).Version.ToString() -ne '1.0.0.0') { throw 'Invalid plugin identity' }
foreach ($name in @('OpsisNewsCrawler.Core.dll','OpsisNewsCrawler.Windows.dll')) {
    if ((Get-Item -LiteralPath (Join-Path $root $name)).VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw "Stale plugin file: $name" }
}
# Enumerate without following directory junctions. Validate names and content before publishing.
$pending = New-Object 'System.Collections.Generic.Stack[string]'
$pending.Push($root)
$files = New-Object 'System.Collections.Generic.List[string]'
[long]$bytes = 0
[int]$count = 0
while ($pending.Count -gt 0) {
    $dir = $pending.Pop()
    foreach ($item in Get-ChildItem -LiteralPath $dir -Force) {
        $count++
        if ($count -gt 20000 -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unsafe plugin package tree' }
        if ($item.Name.EndsWith('.') -or $item.Name.EndsWith(' ') -or $item.Name -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)') { throw 'Unsafe package name' }
        if ($item.PSIsContainer) { $pending.Push($item.FullName); continue }
        $bytes += $item.Length
        if ($bytes -gt 2GB) { throw 'Expanded package exceeds host quota' }
        $files.Add($item.FullName)
    }
}
New-Item -ItemType Directory -Force (Split-Path -Parent $out) | Out-Null
$tmp = $out + '.' + [guid]::NewGuid().ToString('N') + '.partial'
try {
    $archive = [IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files | Sort-Object) {
            $rel = $file.Substring($root.Length+1).Replace('\','/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file,$rel,[IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose() }
    if ((Get-Item -LiteralPath $tmp).Length -gt 512MB) { throw 'Compressed package exceeds host quota' }
    $archive = [IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw 'Archive entry count mismatch' }
        foreach ($file in $files) {
            $rel = $file.Substring($root.Length+1).Replace('\','/')
            $z = $archive.GetEntry($rel)
            if ($null -eq $z -or $z.Length -ne (Get-Item -LiteralPath $file).Length) { throw "Archive missing $rel" }
            $stream = $z.Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) { throw "Archive digest differs: $rel" }
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $tmp -Destination $out -Force
    $hash = (Get-FileHash -LiteralPath $out -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$out.sha256","$hash  NewsCrawler-Plugin.zip" + [Environment]::NewLine)
    Write-Host "Verified plugin package $version / $hash"
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force }
}
