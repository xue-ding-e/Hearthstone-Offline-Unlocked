#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Stage,
    [Parameter(Mandatory)] [psobject] $Pin
)

# Only the extracted, digest-checked offline runtime in build-release's private staging folder is edited.
# Reproduce installer/stage.py's Debug engine settings. The source engine has no game references.
$ErrorActionPreference = 'Stop'
$app = Join-Path $Stage 'offline/app'
$releaseFile = Join-Path $app 'release.json'
$payloadFile = Join-Path $app 'payload.json'
$release = Get-Content -LiteralPath $releaseFile -Raw | ConvertFrom-Json
$payload = Get-Content -LiteralPath $payloadFile -Raw | ConvertFrom-Json
$key = 'BepInEx/plugins/SabberStoneCore.dll'
$destination = Join-Path "$app/payload" $key
$baseHash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
if ($release.schema -ne 1 -or $payload.schema -ne 1 -or $release.version -cne $Pin.version -or
    $release.sourceRevision -cne $Pin.source_revision -or $payload.sourceRevision -cne $release.sourceRevision -or
    $payload.engineSha256 -ne $baseHash -or $payload.files.$key -ne $baseHash) {
    throw 'The original launcher and engine do not match their manifests.'
}

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $Stage 'engine-build'
& dotnet build "$root/engine/SabberStoneCore/SabberStoneCore.csproj" -c Debug -f netstandard2.1 `
    -p:EngineSource=true -p:Installer=true -p:NuGetAudit=false -p:DebugType=none -p:DebugSymbols=false `
    -p:Deterministic=true "-p:PathMap=$root=/_/" --artifacts-path $artifacts -v:q -clp:ErrorsOnly
if ($LASTEXITCODE) { throw 'Offline engine build failed.' }
$dll = Join-Path $artifacts 'bin/SabberStoneCore/debug_netstandard2.1/SabberStoneCore.dll'
$hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash

if (!$Pin.engine) {
    if ($hash -ne $baseHash) {
        throw 'The source engine changed. Verify the new build and update the offline pin before distributing it.'
    }
    Write-Host 'Original offline engine reproduced.'
    return
}

$update = $Pin.engine
if ($hash -ne $update.sha256 -or $hash -eq $baseHash -or $update.source_revision -cnotmatch '^[0-9a-f]{40}$' -or
    $update.version -notmatch '^\d+\.\d+\.\d+-[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*$' -or
    $update.version.Length -gt 64 -or $update.version -eq $release.version) {
    throw 'Unverified engine update. Compare the tested Debug netstandard2.1 build with .ci/offline-runtime.json.'
}

[IO.File]::Copy($dll, $destination, $true)
$release.version = $update.version
$release.sourceRevision = $update.source_revision
$payload.sourceRevision = $update.source_revision
$payload.files.$key = $payload.engineSha256 = $hash
[IO.File]::WriteAllText($releaseFile, ($release | ConvertTo-Json) + "`n", [Text.Encoding]::ASCII)
[IO.File]::WriteAllText($payloadFile, ($payload | ConvertTo-Json -Depth 8) + "`n", [Text.Encoding]::ASCII)

$noticePath = Join-Path $app 'SOURCE.txt'
$notice = [IO.File]::ReadAllText($noticePath)
$notice = $notice.Replace("SoloStone $($Pin.version):", "SoloStone $($update.version):")
$notice = $notice.Replace("Commit:  $($Pin.source_revision)", "Launcher and plugin commit:  $($Pin.source_revision)`n  Rules engine commit:         $($update.source_revision)")
$notice = $notice.Replace('(the repository address was not set when this was built)', 'SoloStone internal Git repository (ask the person who provided this package for the source).')
if (!$notice.Contains($update.source_revision) -or !$notice.Contains($Pin.source_revision)) {
    throw 'Missing source attribution for the two builds.'
}
[IO.File]::WriteAllText($noticePath, $notice, [Text.UTF8Encoding]::new($false))
Write-Host "Verified offline engine $($update.version) for the existing launcher and plugin."
