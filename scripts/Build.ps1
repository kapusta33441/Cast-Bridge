param([switch]$Release, [switch]$Screenshots, [switch]$Integration, [string]$Sources="upstream", [string]$InnoCompiler="")
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$version = (Get-Content VERSION -Raw).Trim()
if ($version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-rc\.[1-9]\d*)?$') { throw 'Invalid VERSION' }
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") { throw 'Tag does not match VERSION' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$package = "dist\CastBridge-$version-win-x64"
New-Item -ItemType Directory -Force -Path $package,build | Out-Null
$numeric = $version.Split('-')[0]
@"
using System.Reflection;
[assembly: AssemblyVersion("$numeric.0")]
[assembly: AssemblyInformationalVersion("$version")]
[assembly: AssemblyProduct("CastBridge")]
"@ | Set-Content -Encoding ASCII build\Version.cs
$common = @('/nologo','/platform:x64','/codepage:65001','/optimize+','/warnaserror+','/win32icon:assets\CastBridge.ico','/win32manifest:src\app.manifest','build\Version.cs')
$gui = @("/lib:$framework\WPF",'/r:WindowsBase.dll','/r:PresentationCore.dll','/r:PresentationFramework.dll','/r:System.Xaml.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/resource:src\Shell.xaml,Shell.xaml','/resource:assets\Devices.xaml,Devices.xaml','src\*.cs')
& $compiler /target:winexe "/out:$package\CastBridge.exe" @common @gui
if ($LASTEXITCODE) { throw 'CastBridge build failed' }
Copy-Item src\App.config "$package\CastBridge.exe.config"
Copy-Item engine/uxplay.conf $package
if (!(Test-Path tests\Tests.cs)) { throw 'Missing tests' }
& {
    & $compiler /target:exe /main:Tests /out:build\Tests.exe @common @gui tests\Tests.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    Copy-Item engine/uxplay.conf build
    Copy-Item src\App.config build\Tests.exe.config
    $options = @()
    if ($Screenshots) { $options += 'screenshots' }
    if ($Integration) { $options += 'integration' }
    & .\build\Tests.exe @options
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
function Get-ArchiveDigest($path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $inputStream = [IO.File]::OpenRead((Resolve-Path $path).Path)
    try {
        [BitConverter]::ToString($sha.ComputeHash($inputStream)).Replace('-','').ToLowerInvariant()
    } finally {
        $inputStream.Dispose()
        $sha.Dispose()
    }
}
if ($Release) {
    $sourcesDir = (Resolve-Path $Sources).Path
    $upstream = foreach ($line in Get-Content engine/sources.sha256) {
        if ($line -notmatch '^([0-9a-f]{64})  ([\w.-]+)$') { throw 'Invalid source lock' }
        $expected = $Matches[1]
        $inputFile = Join-Path $sourcesDir $Matches[2]
        if ((Get-ArchiveDigest $inputFile) -ne $expected) { throw "Source mismatch: $inputFile" }
        Get-Item $inputFile
    }
    $components = Import-Csv build/runtime/components.csv
    foreach ($item in $components) {
        if ($item.Source -like 'mingw-*' -and $upstream.Name -notcontains "$($item.Source)-$($item.Version).src.tar.zst") {
            throw "Missing corresponding source for $($item.Package) $($item.Version)"
        }
    }
    Copy-Item README.md,README.ru.md,LICENSE,THIRD_PARTY_NOTICES.md,CHANGELOG.md $package
    New-Item -ItemType Directory -Path "$package\engine","$package\docs" -Force | Out-Null
    Copy-Item engine/*.patch,engine/*.txt,engine/*.sh,engine/sources.sha256,engine/uxplay.conf "$package\engine"
    Copy-Item docs/*.png,docs/*.md "$package\docs"
    $zip = "$package-portable.zip"
    $files = @('CastBridge.exe','CastBridge.exe.config','uxplay.conf','LICENSE','THIRD_PARTY_NOTICES.md','CHANGELOG.md','README.md','README.ru.md')
    $files += Get-ChildItem engine/*.patch,engine/*.txt,engine/*.sh,engine/sources.sha256,engine/uxplay.conf,docs/*.png,docs/*.md | ForEach-Object { $_.Directory.Name + '\' + $_.Name }
    $runtime = (Resolve-Path build/runtime).Path
    $files += foreach ($entry in Get-ChildItem $runtime -Recurse -File) {
        $relative = 'runtime' + $entry.FullName.Substring($runtime.Length)
        $target = Join-Path $package $relative
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        Copy-Item -LiteralPath $entry.FullName -Destination $target
        $relative
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Add-Type -AssemblyName System.IO.Compression
    $stream = [IO.File]::Create((Join-Path $PWD $zip))
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in $files) {
                $inputFile = (Resolve-Path -LiteralPath (Join-Path $package $file)).Path
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$inputFile,$file.Replace('\','/')) | Out-Null
            }
        } finally { $archive.Dispose() }
    } finally { $stream.Dispose() }
    $installer = "$package-setup.exe"
    if (!$InnoCompiler) { $InnoCompiler = $env:INNO_COMPILER }
    if (!$InnoCompiler -or !(Test-Path $InnoCompiler)) { throw 'Specify -InnoCompiler with the full path to Inno Setup 6.7.4 ISCC.exe' }
    & $InnoCompiler "/DAppVersion=$version" installer/CastBridge.iss
    if ($LASTEXITCODE) { throw 'Inno Setup compilation failed' }
    $sourceZip = "dist\CastBridge-$version-source.zip"
    $sourceStream = [IO.File]::Create((Join-Path $PWD $sourceZip))
    $archive = [IO.Compression.ZipArchive]::new($sourceStream,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $repoFiles = @(Get-ChildItem .gitignore,.gitattributes,LICENSE,*.md,VERSION,Build.cmd -Force -File)
        $repoFiles += Get-ChildItem .github,assets,docs,engine,installer,scripts,src,tests -Recurse -File -Force
        foreach ($entry in $repoFiles) {
            $relative = $entry.FullName.Substring($PWD.Path.Length+1).Replace('\','/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$entry.FullName,$relative) | Out-Null
        }
        foreach ($entry in $upstream) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$entry.FullName,("upstream/"+$entry.Name),[IO.Compression.CompressionLevel]::NoCompression) | Out-Null
        }
    } finally { $archive.Dispose() }
    $checksums = foreach ($artifact in $installer,$zip,$sourceZip) {
        (Get-ArchiveDigest $artifact) + "  " + (Split-Path $artifact -Leaf)
    }
    $checksums | Set-Content -Encoding ASCII dist\SHA256SUMS.txt
}



