param(
    [Parameter(Mandatory=$true)][string]$MsysRoot,
    [Parameter(Mandatory=$true)][string]$Engine,
    [Parameter(Mandatory=$true)][string]$CodecBin,
    [Parameter(Mandatory=$true)][string]$Destination,
    [switch]$Plan
)
$ErrorActionPreference='Stop'
$prefix = (Resolve-Path (Join-Path $MsysRoot 'ucrt64')).Path
$bin = Join-Path $prefix 'bin'
$dump = Join-Path $bin 'objdump.exe'
$pending = [Collections.Generic.Queue[string]]::new()
$files = @{}
$owners = @{}
$packages = @{}
$notices = @{}
$plugins = 'coreelements','app','playback','autodetect','typefindfunctions','videoparsersbad','videoconvertscale',
    'libav','audioconvert','audioresample','audioparsers','level','volume','d3d11','d3d','wasapi2','wasapi','directsound'
foreach ($plugin in $plugins) { $pending.Enqueue("lib/gstreamer-1.0/libgst$plugin.dll") }
$pending.Enqueue('bin/uxplay.exe')
$pending.Enqueue('bin/gst-inspect-1.0.exe')
$pending.Enqueue('libexec/gstreamer-1.0/gst-plugin-scanner.exe')
$database = Join-Path $MsysRoot 'var/lib/pacman/local'
foreach ($directory in Get-ChildItem -Directory $database -Filter 'mingw-w64-ucrt-x86_64-*') {
    $desc = [IO.File]::ReadAllText((Join-Path $directory.FullName 'desc'))
    $fields = @{}
    foreach ($section in ($desc -split '\r?\n\r?\n')) {
        if ($section -match '(?s)^%([A-Z0-9_]+)%\r?\n(.+)') {
            $fields[$Matches[1]] = ($Matches[2].Trim() -replace '\r?\n',' | ')
        }
    }
    $key = $fields.NAME
    $packages[$key] = $fields
    $notices[$key] = @()
    foreach ($entry in [IO.File]::ReadLines((Join-Path $directory.FullName 'files'))) {
        if ($entry -match '^ucrt64/(.+\.(dll|exe))$') { $owners[$Matches[1]] = $key }
        if ($entry -match '^ucrt64/(share/licenses/.*[^/])$') { $notices[$key] += $Matches[1] }
    }
}
$rows = while ($pending.Count -gt 0) {
    $relative = $pending.Dequeue()
    if ($files.ContainsKey($relative)) { continue }
    $source = Join-Path $prefix $relative
    $name = Split-Path $relative -Leaf
    $package = $owners[$relative]
    if ($name -eq 'uxplay.exe') {
        $source = $Engine
        $package = 'UxPlay'
        $meta = @{VERSION='0555e0e3a8e910443940a5be53c42fcaa813341c';LICENSE='GPL-3.0-or-later';BASE='UxPlay'}
    } elseif ($name -match '^(avcodec|avfilter|avformat|avutil|swresample|swscale)-\d+\.dll$') {
        $package = 'FFmpeg'
        $meta = @{VERSION='9.1';LICENSE='LGPL-2.1-or-later';BASE='FFmpeg'}
        if (!$Plan) { $source = Join-Path $CodecBin $name }
    } else {
        if (!$package) { throw "Unknown file owner for $relative" }
        $meta = $packages[$package]
    }
    $files[$relative] = (Resolve-Path $source).Path
    [pscustomobject]@{File=$relative;Package=$package;Version=$meta.VERSION;License=$meta.LICENSE;Source=$meta.BASE}
    if ($Plan -and $package -eq 'FFmpeg') { continue }
    $imports = & $dump -p $source
    if ($LASTEXITCODE) { throw "Cannot read $source" }
    foreach ($line in $imports) {
        if ($line -notmatch 'DLL Name:\s+(\S+)') { continue }
        $dependency = $Matches[1]
        if (Test-Path -LiteralPath (Join-Path $bin $dependency)) {
            $pending.Enqueue("bin/$dependency")
        } elseif ($dependency -notmatch '^(api|ext)-ms-' -and !(Test-Path (Join-Path ([Environment]::SystemDirectory) $dependency))) {
            throw "Unresolved import $dependency from $relative"
        }
    }
}
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$rows | Sort-Object File | Export-Csv (Join-Path $Destination 'components.csv') -Encoding UTF8 -NoTypeInformation
if ($Plan) { return }
foreach ($relative in $files.Keys) {
    $target = Join-Path $Destination $relative
    New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null
    Copy-Item -LiteralPath $files[$relative] -Destination $target
}
foreach ($key in ($rows.Package | Sort-Object -Unique)) {
    foreach ($notice in $notices[$key]) {
        $target = Join-Path $Destination $notice
        New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $prefix $notice) -Destination $target
    }
}
