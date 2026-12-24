#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $OutDir,
    [string] $WindowsBuild,
    [string] $LinuxBuild,
    [string] $SandboxApp
)

$ErrorActionPreference = 'Stop'
if (!$WindowsBuild -and !$LinuxBuild -and !$SandboxApp) { throw 'Specify at least one input build.' }
$output = [IO.Path]::GetFullPath($OutDir)
if ((Test-Path -LiteralPath $output) -and (Get-ChildItem -LiteralPath $output -Force)) {
    throw 'Choose a new output directory. Existing packages are preserved.'
}
[void][IO.Directory]::CreateDirectory($output)
$root = Split-Path -Parent $PSScriptRoot
$packages = [Collections.Generic.List[string]]::new()

function Get-LabFiles([string] $Source, [string] $Role) {
    $folder = (Resolve-Path -LiteralPath $Source).Path
    if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Build roots cannot be links.'
    }
    $rows = [ordered]@{}
    foreach ($item in Get-ChildItem -LiteralPath $folder -Force -Recurse) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Links are not package inputs.' }
        if ($item.PSIsContainer) { continue }
        $relative = [IO.Path]::GetRelativePath($folder, $item.FullName).Replace('\', '/')
        if ($relative -match '(^|/)(Assembly-CSharp|UnityEngine|blizzard\.|Hearthstone|classic-v2\.xml|\.env|\.git|saves/|matches/|reports/|credentials|private/|operator\.)|\.(pfx|key|pem|pub|jsonl|pdb|log|dmp|tmp)$') {
            throw "Unexpected client or private file in $Role build."
        }
        $notice = $relative -match '^(?:LICENSE|NOTICE|LICENSE-ADDITIONAL-PERMISSION\.md|LICENSES/[^/]+\.txt)$'
        if (!$notice -and $Role -eq 'app' -and
            $relative -notmatch '^(?:[^/]+\.dll|SoloStone\.exe(?:\.config)?|SOURCE\.txt|NOTICE\.txt|payload\.json|release\.json|payload/.+)$') {
            throw 'Unrecognized launcher entry. Package a fresh validated build.'
        }
        if (!$notice -and $Role -ne 'app' -and
            $relative -notmatch '^(?:(?:[^/]+/)?[^/]+\.dll|[^/]+\.so|SoloStone\.(?:Platform|MatchLab|Server\.Host)(?:\.exe)?|createdump(?:\.exe)?|web\.config|[^/]+\.json)$') {
            throw "Unrecognized file in $Role. Package a fresh publish directory."
        }
        if ($Role -ne 'app' -and ($relative -match 'BepInEx|0Harmony|SoloStone.NativePlatform' -or
            ($relative -match '\.json$' -and $relative -notmatch '^SoloStone\.(MatchLab|Server\.Host|Platform)\.(deps|runtimeconfig|staticwebassets\.endpoints)\.json$'))) {
            throw "Unexpected runtime file in $Role build."
        }
        if ($Role -eq 'player' -and $relative -match 'SoloStone\.(Platform|Server\.Host)') {
            throw 'The player archive cannot contain the host.'
        }
        if ($Role -eq 'app' -and $relative -match '\.json$' -and $relative -notin 'payload.json', 'release.json') {
            throw 'Unexpected launcher data file.'
        }
        $rows["$Role/$relative"] = $item.FullName
    }
    foreach ($notice in 'NOTICE', 'LICENSE', 'LICENSE-ADDITIONAL-PERMISSION.md') {
        if (!$rows.Contains("$Role/$notice")) { throw "Missing notice $notice" }
    }
    foreach ($guide in 'TESTER-START.md', 'MATCH-LAB.md', 'OFFLINE-VERSIONS.md') { $rows[$guide] = Join-Path $root "docs/$guide" }
    if ($Role -eq 'platform') { $rows['SERVER-OPERATIONS.md'] = Join-Path $root 'docs/SERVER-OPERATIONS.md' }
    return $rows
}

function Write-LabArchive([string] $Name, [Collections.IDictionary] $Entries, [string] $Required) {
    if (!$Entries.Contains($Required)) { throw "Missing entry point $Required" }
    $path = Join-Path $output $Name
    $file = [IO.File]::Open($path, [IO.FileMode]::CreateNew)
    try {
        if ($Name.EndsWith('.zip')) {
            $zip = [IO.Compression.ZipArchive]::new($file, [IO.Compression.ZipArchiveMode]::Create, $true)
            try {
                foreach ($entry in $Entries.GetEnumerator()) {
                    if ($entry.Key -match '\.cmd$') {
                        $lines = [IO.File]::ReadAllLines($entry.Value)
                        $bytes = [Text.Encoding]::ASCII.GetBytes(($lines -join "`r`n") + "`r`n")
                        $stream = $zip.CreateEntry($entry.Key).Open()
                        try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
                    } else {
                        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                            $zip, $entry.Value, $entry.Key, [IO.Compression.CompressionLevel]::Fastest)
                    }
                }
            } finally { $zip.Dispose() }
        } else {
            $gzip = [IO.Compression.GZipStream]::new($file, [IO.Compression.CompressionLevel]::Optimal, $true)
            try {
                $tar = [System.Formats.Tar.TarWriter]::new($gzip, $true)
                try {
                    foreach ($item in $Entries.GetEnumerator()) {
                        $entry = [System.Formats.Tar.PaxTarEntry]::new([System.Formats.Tar.TarEntryType]::RegularFile, $item.Key)
                        $executable = $item.Key -in 'platform/SoloStone.Platform', 'platform/SoloStone.Server.Host', 'platform/createdump'
                        $entry.Mode = [IO.UnixFileMode]$(if ($executable) { 493 } else { 420 })
                        $stream = [IO.File]::OpenRead($item.Value)
                        try {
                            $entry.DataStream = $stream
                            $tar.WriteEntry($entry)
                        } finally { $stream.Dispose() }
                    }
                } finally { $tar.Dispose() }
            } finally { $gzip.Dispose() }
        }
    } finally { $file.Dispose() }
    $packages.Add($Name)
    Write-Host "$Name   $($Entries.Count) entries"
}

if ($WindowsBuild) {
    $win = (Resolve-Path -LiteralPath $WindowsBuild).Path
    $player = Get-LabFiles (Join-Path $win 'player') 'player'
    foreach ($name in '02-Player.cmd', '03-Local-Pair.cmd', '04-Create.cmd', '05-Join.cmd') {
        $player[$name] = Join-Path $win $name
    }
    Write-LabArchive 'SoloStone-Players-win-x64.zip' $player 'player/SoloStone.MatchLab.exe'
    $hostFiles = Get-LabFiles (Join-Path $win 'platform') 'platform'
    $hostFiles['01-Platform.cmd'] = Join-Path $win '01-Platform.cmd'
    Write-LabArchive 'SoloStone-Platform-win-x64.zip' $hostFiles 'platform/SoloStone.Platform.exe'
}
if ($LinuxBuild) {
    $linux = Get-LabFiles (Join-Path $LinuxBuild 'platform') 'platform'
    Write-LabArchive 'SoloStone-Platform-linux-x64.tar.gz' $linux 'platform/SoloStone.Platform'
}
if ($SandboxApp) {
    # Only the launcher's clean app directory from installer/build.ps1. Never point this at an installation.
    $solo = Get-LabFiles $SandboxApp 'app'
    foreach ($marker in 'app/release.json', 'app/payload.json') {
        if (!$solo.Contains($marker)) { throw 'Use the validated offline launcher build.' }
    }
    $manifest = Get-Content -LiteralPath $solo['app/payload.json'] -Raw | ConvertFrom-Json
    $release = Get-Content -LiteralPath $solo['app/release.json'] -Raw | ConvertFrom-Json
    $content = @($solo.Keys | Where-Object { $_.StartsWith('app/payload/') })
    if (!$content.Count -or $manifest.sourceRevision -ne $release.sourceRevision -or
        $content.Count -ne @($manifest.files.PSObject.Properties).Count) { throw 'Mismatched launcher builds.' }
    foreach ($key in $content) {
        $relative = $key.Substring('app/payload/'.Length)
        $expected = $manifest.files.PSObject.Properties[$relative].Value
        if (!$expected -or (Get-FileHash -LiteralPath $solo[$key] -Algorithm SHA256).Hash -ne $expected) {
            throw 'Unverified launcher payload.'
        }
    }
    foreach ($name in '10-Prepare-Game.cmd', '11-Play-Solo.cmd', '12-Play-Unlocked.cmd') { $solo[$name] = Join-Path $PSScriptRoot "tools/$name" }
    Write-LabArchive 'SoloStone-Sandbox-win-x64.zip' $solo 'app/SoloStone.exe'
}
$digests = foreach ($name in $packages | Sort-Object) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $output $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
[IO.File]::WriteAllText((Join-Path $output 'SHA256SUMS.txt'), ($digests -join "`n") + "`n", [Text.Encoding]::ASCII)
