[CmdletBinding()]
param(
    [string] $Dotnet = 'dotnet',
    [string] $OutDir = (Join-Path $PSScriptRoot 'publish/windows-x64'),
    [string] $Runtime = 'win-x64',
    [switch] $FrameworkDependent
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$destination = [IO.Path]::GetFullPath($OutDir)
if ((Test-Path -LiteralPath $destination) -and (Get-ChildItem -Force -LiteralPath $destination)) {
    throw 'Use a new output folder. Existing builds and user data are never overwritten.'
}
$null = New-Item -ItemType Directory -Force -Path $destination
$intermediate = Join-Path ([IO.Path]::GetTempPath()) ('solostone-publish-' + [Guid]::NewGuid().ToString('N'))
$targets = [ordered]@{ 'platform' = 'SoloStone.Platform' }
if ($Runtime.StartsWith('win-')) { $targets['player'] = 'SoloStone.MatchLab' }
Push-Location -LiteralPath $repo
try {
    foreach ($entry in $targets.GetEnumerator()) {
        $project = Join-Path $PSScriptRoot ('src/' + $entry.Value + '/' + $entry.Value + '.csproj')
        $target = Join-Path $destination $entry.Key
        $selfContained = (-not $FrameworkDependent).ToString().ToLowerInvariant()
        & $Dotnet publish $project --configuration Release -r $Runtime --self-contained $selfContained --output $target --artifacts-path $intermediate -p:NuGetAudit=false -p:DebugType=None -p:DebugSymbols=false --nologo -v:q
        if ($LASTEXITCODE -ne 0) { throw "Publish failed for $($entry.Key)" }
        if (Get-ChildItem -LiteralPath $target -Recurse -File | Where-Object {
            $_.Name -match '^(Assembly-CSharp|Blizzard\.|UnityEngine|Hearthstone|BepInEx|classic-v2\.xml|overlay-[0-9]+\.xml)|\.jsonl$'
        }) { throw 'Client files or journals found in the output.' }
        if ($entry.Key -eq 'player' -and (Test-Path (Join-Path $target 'SoloStone.Server.Host.dll'))) {
            throw 'The player package must not embed a host.'
        }
        foreach ($notice in 'LICENSE', 'NOTICE', 'LICENSE-ADDITIONAL-PERMISSION.md', 'LICENSES') {
            Copy-Item -LiteralPath (Join-Path $repo $notice) -Destination $target -Recurse
        }
    }
    foreach ($guide in 'MATCH-LAB.md', 'TESTER-START.md', 'SERVER-OPERATIONS.md', 'OFFLINE-VERSIONS.md') {
        Copy-Item -LiteralPath (Join-Path $repo "docs/$guide") -Destination $destination
    }
    if ($Runtime.StartsWith('win-')) {
        $local = @('@echo off', 'setlocal', 'start "SoloStone Platform" "%~dp0platform\SoloStone.Platform.exe" --open',
            'start "SoloStone Players" "%~dp0player\SoloStone.MatchLab.exe" --pair')
        [IO.File]::WriteAllLines((Join-Path $destination '00-Start-Local.cmd'), $local, [Text.Encoding]::ASCII)
        $commands = [ordered]@{
            '01-Platform.cmd' = 'platform\SoloStone.Platform.exe" --open'
            '02-Player.cmd' = 'player\SoloStone.MatchLab.exe"'
            '03-Local-Pair.cmd' = 'player\SoloStone.MatchLab.exe" --pair'
            '04-Create.cmd' = 'player\SoloStone.MatchLab.exe" --create'
            '05-Join.cmd' = 'player\SoloStone.MatchLab.exe" --connect'
        }
        foreach ($entry in $commands.GetEnumerator()) {
            $lines = @('@echo off', 'setlocal', ('"%~dp0' + $entry.Value), 'if errorlevel 1 pause')
            [IO.File]::WriteAllText((Join-Path $destination $entry.Key), ($lines -join [Environment]::NewLine) + [Environment]::NewLine, [Text.Encoding]::ASCII)
        }
    }
    Write-Output "Built $destination"
}
finally { Pop-Location }
