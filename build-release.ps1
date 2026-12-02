#Requires -Version 7
<#
.SYNOPSIS
    Builds the release downloads of Kokiri Save Manager for Windows, Linux and macOS.

.DESCRIPTION
    The builds are framework-dependent: they need the .NET 10 Runtime on the user's system and stay small
    (one program file per system). Run it on any system with the .NET 10 SDK and PowerShell 7:

        ./build-release.ps1

    Result in artifacts/release:
        KokiriSaveManager-win-x64.zip        KokiriSaveManager.exe + LICENSE
        KokiriSaveManager-linux-x64.tar.gz   KokiriSaveManager (executable) + LICENSE
        KokiriSaveManager-osx-arm64.zip      Kokiri Save Manager.app (Apple Silicon) + LICENSE
        KokiriSaveManager-osx-x64.zip        Kokiri Save Manager.app (Intel) + LICENSE
        SHA256SUMS.txt                       checksums of the four files
#>
param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts/release')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression

$project = Join-Path $PSScriptRoot 'Kokiri Save Manager.csproj'
$license = Join-Path $PSScriptRoot 'LICENSE'
$appName = 'Kokiri Save Manager'
$exeName = 'KokiriSaveManager'
$bundleId = 'io.github.xvotexx.kokirisavemanager'

# Version from the project file, e.g. "1.0.0" or "1.1.0-beta"
[xml]$xml = Get-Content $project
$prefix = ($xml.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ } | Select-Object -First 1)
$suffix = ($xml.Project.PropertyGroup | ForEach-Object { $_.VersionSuffix } | Where-Object { $_ } | Select-Object -First 1)
$version = if ($suffix) { "$prefix-$suffix" } else { $prefix }
Write-Host "Kokiri Save Manager $version" -ForegroundColor Green

$work = Join-Path ([IO.Path]::GetTempPath()) "ksm-release-$([Guid]::NewGuid().ToString('N'))"
if (Test-Path $OutputDirectory) { Remove-Item $OutputDirectory -Recurse -Force }
New-Item -ItemType Directory -Force $OutputDirectory, $work | Out-Null

# Unix permissions: rwxr-xr-x for programs, rw-r--r-- for everything else.
$executable = [IO.UnixFileMode]'UserRead, UserWrite, UserExecute, GroupRead, GroupExecute, OtherRead, OtherExecute'
$regular = [IO.UnixFileMode]'UserRead, UserWrite, GroupRead, OtherRead'

function Publish([string]$rid) {
    $dir = Join-Path $work $rid
    Write-Host "  publishing $rid ..."
    dotnet publish $project -c Release -r $rid --self-contained false -p:PublishSingleFile=true -o $dir --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }
    return $dir
}

# entries: @{ Source = file path or byte[]; Name = path in the archive; Mode = UnixFileMode }
function New-Zip([string]$path, [object[]]$entries, [switch]$UnixPermissions) {
    $stream = [IO.File]::Create($path)
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
    foreach ($e in $entries) {
        $entry = $zip.CreateEntry($e.Name, [IO.Compression.CompressionLevel]::SmallestSize)
        if ($UnixPermissions) { $entry.ExternalAttributes = (0x8000 -bor [int]$e.Mode) -shl 16 }   # S_IFREG | mode
        $out = $entry.Open()
        $bytes = if ($e.Source -is [byte[]]) { $e.Source } else { [IO.File]::ReadAllBytes($e.Source) }
        $out.Write($bytes, 0, $bytes.Length)
        $out.Dispose()
    }
    $zip.Dispose(); $stream.Dispose()
    # macOS only reads the permissions when an entry says it was made on Unix ("version made by", high byte = 3).
    if ($UnixPermissions) { Set-ZipMadeOnUnix $path }
}

function Set-ZipMadeOnUnix([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    for ($i = 0; $i -le $b.Length - 46; $i++) {
        if ($b[$i] -eq 0x50 -and $b[$i + 1] -eq 0x4B -and $b[$i + 2] -eq 0x01 -and $b[$i + 3] -eq 0x02) {
            $b[$i + 5] = 3
            $i += 45 + [BitConverter]::ToUInt16($b, $i + 28) + [BitConverter]::ToUInt16($b, $i + 30) + [BitConverter]::ToUInt16($b, $i + 32)
        }
    }
    [IO.File]::WriteAllBytes($path, $b)
}

function New-TarGz([string]$path, [object[]]$entries) {
    $file = [IO.File]::Create($path)
    $gzip = [IO.Compression.GZipStream]::new($file, [IO.Compression.CompressionLevel]::SmallestSize)
    $tar = [Formats.Tar.TarWriter]::new($gzip, [Formats.Tar.TarEntryFormat]::Pax, $false)
    foreach ($e in $entries) {
        $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::RegularFile, $e.Name)
        $entry.Mode = $e.Mode
        $entry.ModificationTime = [DateTimeOffset]::UtcNow
        $entry.DataStream = [IO.MemoryStream]::new([IO.File]::ReadAllBytes($e.Source))
        $tar.WriteEntry($entry)
    }
    $tar.Dispose(); $gzip.Dispose(); $file.Dispose()
}

# macOS icon (.icns) from the PNG images we already have: 512 px (ic09) and the 256 px image of the .ico (ic08).
function New-Icns {
    $images = [Collections.Generic.List[object]]::new()
    $images.Add(@('ic09', [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'Assets/app-icon.png'))))
    $ico = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'Assets/app-icon.ico'))
    for ($i = 0; $i -lt [BitConverter]::ToUInt16($ico, 4); $i++) {
        $o = 6 + 16 * $i
        if ($ico[$o] -ne 0) { continue }                       # width 0 = 256 px
        $size = [BitConverter]::ToInt32($ico, $o + 8); $offset = [BitConverter]::ToInt32($ico, $o + 12)
        if ($ico[$offset] -eq 0x89 -and $ico[$offset + 1] -eq 0x50) { $images.Add(@('ic08', $ico[$offset..($offset + $size - 1)])) }
    }
    $body = [IO.MemoryStream]::new()
    foreach ($img in $images) {
        $data = [byte[]]$img[1]
        $body.Write([Text.Encoding]::ASCII.GetBytes($img[0]))
        $len = [BitConverter]::GetBytes([int]($data.Length + 8)); [Array]::Reverse($len); $body.Write($len)
        $body.Write($data)
    }
    $result = [IO.MemoryStream]::new()
    $result.Write([Text.Encoding]::ASCII.GetBytes('icns'))
    $total = [BitConverter]::GetBytes([int]($body.Length + 8)); [Array]::Reverse($total); $result.Write($total)
    $result.Write($body.ToArray())
    return , $result.ToArray()    # the comma keeps the byte[] whole (PowerShell would unroll it)
}

function New-InfoPlist {
    $plist = @"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>$appName</string>
    <key>CFBundleDisplayName</key><string>$appName</string>
    <key>CFBundleIdentifier</key><string>$bundleId</string>
    <key>CFBundleVersion</key><string>$version</string>
    <key>CFBundleShortVersionString</key><string>$prefix</string>
    <key>CFBundleExecutable</key><string>$exeName</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
"@
    return , [Text.Encoding]::UTF8.GetBytes($plist.Replace("`r`n", "`n"))
}

try {
    # Windows: the program and the license.
    $dir = Publish 'win-x64'
    New-Zip (Join-Path $OutputDirectory "$exeName-win-x64.zip") @(
        @{ Source = (Join-Path $dir "$exeName.exe"); Name = "$exeName.exe" },
        @{ Source = $license; Name = 'LICENSE' })

    # Linux: a tar.gz keeps the execute permission (a zip made on Windows cannot).
    $dir = Publish 'linux-x64'
    New-TarGz (Join-Path $OutputDirectory "$exeName-linux-x64.tar.gz") @(
        @{ Source = (Join-Path $dir $exeName); Name = "$exeName/$exeName"; Mode = $executable },
        @{ Source = (Join-Path $PSScriptRoot 'Assets/app-icon.png'); Name = "$exeName/app-icon.png"; Mode = $regular },
        @{ Source = $license; Name = "$exeName/LICENSE"; Mode = $regular })

    # macOS: a real .app bundle (icon in Finder and Dock), once for Apple Silicon and once for Intel.
    $icns = New-Icns
    $plist = New-InfoPlist
    foreach ($rid in 'osx-arm64', 'osx-x64') {
        $dir = Publish $rid
        $app = "$appName.app/Contents"
        New-Zip (Join-Path $OutputDirectory "$exeName-$rid.zip") -UnixPermissions @(
            @{ Source = (Join-Path $dir $exeName); Name = "$app/MacOS/$exeName"; Mode = $executable },
            @{ Source = $plist; Name = "$app/Info.plist"; Mode = $regular },
            @{ Source = $icns; Name = "$app/Resources/AppIcon.icns"; Mode = $regular },
            @{ Source = $license; Name = 'LICENSE'; Mode = $regular })
    }

    # Checksums, so downloads can be verified.
    $sums = Get-ChildItem $OutputDirectory -File | Sort-Object Name | ForEach-Object {
        "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'SHA256SUMS.txt'), ($sums -join "`n") + "`n")

    Write-Host "`nDone: $OutputDirectory" -ForegroundColor Green
    Get-ChildItem $OutputDirectory -File | Sort-Object Name | ForEach-Object { "  {0,-38} {1,6:N1} MB" -f $_.Name, ($_.Length / 1MB) }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
