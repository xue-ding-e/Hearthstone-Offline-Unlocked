#requires -Version 7.4
[CmdletBinding()]
param([string]$OutDir, [string]$SandboxBundle, [string]$PlayEndpoint = $env:SOLOSTONE_LAN_ENDPOINT)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$OutDir) { $OutDir = Join-Path $root 'server/publish/release' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
$stage = [IO.Directory]::CreateTempSubdirectory('solostone-platform-').FullName
$win = Join-Path $stage 'win'
$linux = Join-Path $stage 'linux'
Push-Location -LiteralPath $root
try {
    if ((Test-Path -LiteralPath $OutDir) -and (Get-ChildItem -LiteralPath $OutDir -Force)) {
        throw 'Select a fresh output directory for the release.'
    }
    $public = $env:SOLOSTONE_PUBLIC_RELEASE -eq '1'
    if ($public -and ($PlayEndpoint -cne '127.0.0.1:17890' -or !$env:SOLOSTONE_RELEASE_TAG)) {
        throw 'Public release requires the loopback default and a version tag.'
    }
    if ($env:HOU_TESTER_HOST -and (!$public -or [Uri]::CheckHostName($env:HOU_TESTER_HOST) -ne 'Dns' -or
        $env:HOU_TESTER_HOST -cnotmatch '^[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)+$')) {
        throw 'Expected only the tester DNS name.'
    }
    $pack = @{ WindowsBuild = $win; LinuxBuild = $linux; OutDir = $OutDir }
    if ($PlayEndpoint -and !$SandboxBundle) { throw 'The all-in-one launcher needs the pinned sandbox runtime.' }
    if ($SandboxBundle) {
        $runtime = Get-Content -LiteralPath .ci/offline-runtime.json -Raw | ConvertFrom-Json
        $source = (Resolve-Path -LiteralPath $SandboxBundle).Path
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $runtime.sha256) {
            throw 'Unverified offline runtime input.'
        }
        $zip = [IO.Compression.ZipFile]::OpenRead($source)
        try {
            $meta = [IO.StreamReader]::new($zip.GetEntry('app/release.json').Open())
            try { $manifest = $meta.ReadToEnd() | ConvertFrom-Json } finally { $meta.Dispose() }
            if ($manifest.version -ne $runtime.version -or $manifest.sourceRevision -ne $runtime.source_revision) {
                throw 'Mismatched offline runtime version.'
            }
            # Only the verified app is reused. Guides and entry scripts belong to this platform release.
            $inputDir = Join-Path $stage 'offline'
            [IO.Compression.ZipFileExtensions]::ExtractToDirectory($zip, $inputDir)
            $pack.SandboxApp = Join-Path $inputDir 'app'
        } finally { $zip.Dispose() }
        & ./.ci/build-sandbox-engine.ps1 -Stage $stage -Pin $runtime
    }
    ./server/Build-Lab.ps1 -Runtime win-x64 -OutDir $win
    ./server/Build-Lab.ps1 -Runtime linux-x64 -OutDir $linux
    ./server/Pack-Lab.ps1 @pack
    ./installer/Build-ClientSetup.ps1 -Directory $OutDir -Role player
    $setup = Join-Path $OutDir 'SoloStone-Player-Setup.exe'
    $client = Join-Path $OutDir 'SoloStone-Players-win-x64.zip'
    & dotnet run --project installer/SoloStone.ClientSetup.Tests -c Release -p:NuGetAudit=false -- $setup $client
    if ($LASTEXITCODE) { throw 'Installer verification failed.' }
    $assets = @('SoloStone-Player-Setup.exe', 'SoloStone-Players-win-x64.zip',
        'SoloStone-Platform-win-x64.zip', 'SoloStone-Platform-linux-x64.tar.gz')
    if ($SandboxBundle) {
        $sandbox = Join-Path $OutDir 'SoloStone-Sandbox-win-x64.zip'
        ./installer/Build-ClientSetup.ps1 -Directory $OutDir -Role sandbox
        & dotnet run --project installer/SoloStone.ClientSetup.Tests -c Release -p:NuGetAudit=false -- (Join-Path $OutDir 'SoloStone-Sandbox-Setup.exe') $sandbox
        if ($LASTEXITCODE) { throw 'Offline installer verification failed.' }
        $assets += 'SoloStone-Sandbox-win-x64.zip', 'SoloStone-Sandbox-Setup.exe'
        if ($PlayEndpoint) {
            ./installer/Build-ClientSetup.ps1 -Directory $OutDir -Role play -Endpoint $PlayEndpoint
            $quick = Join-Path $OutDir 'SoloStone-Play.exe'
            & dotnet run --project installer/SoloStone.ClientSetup.Tests -c Release -p:NuGetAudit=false -- $quick $client $sandbox $PlayEndpoint
            if ($LASTEXITCODE) { throw 'Combined player verification failed.' }
            $assets += 'SoloStone-Play.exe'
            if ($env:SOLOSTONE_RELEASE_TAG -and !$public) {
                $tag = $env:SOLOSTONE_RELEASE_TAG
                if ($tag -cnotmatch '^platform-v[0-9]+\.[0-9]+\.[0-9]+(-[A-Za-z0-9]+([.-][A-Za-z0-9]+)*)?$' -or $tag.Length -gt 80) {
                    throw 'Invalid LAN tag.'
                }
                $webPort = if ($env:SOLOSTONE_DOWNLOAD_PORT) { [int]$env:SOLOSTONE_DOWNLOAD_PORT } else { 17891 }
                if ($webPort -lt 1024 -or $webPort -gt 65535 -or $webPort -eq [int]$PlayEndpoint.Split(':')[1]) {
                    throw 'Invalid download port.'
                }
                $origin = $PlayEndpoint.Split(':')[0] + ':' + $webPort
                $hash = (Get-FileHash -LiteralPath $quick -Algorithm SHA256).Hash.ToLowerInvariant()
                $plan = Join-Path $stage 'download.txt'
                [IO.File]::WriteAllText($plan, "$origin|$tag|$((Get-Item $quick).Length)|$hash", [Text.Encoding]::ASCII)
                $starter = 'SoloStone-Start.exe'
                $bin = Join-Path $stage 'startup-bin'
                & dotnet build installer/SoloStone.Bootstrap -c Release --artifacts-path $bin "-p:ReleasePlan=$plan" -p:NuGetAudit=false --nologo -v:q
                if ($LASTEXITCODE) { throw 'Download starter build failed.' }
                $built = @(Get-ChildItem (Join-Path $bin 'bin') -Recurse -File -Filter $starter)
                if ($built.Count -ne 1) { throw 'Missing download starter.' }
                $target = Join-Path $OutDir $starter
                [IO.File]::Copy($built[0].FullName, $target, $false)
                & dotnet run --project installer/SoloStone.ClientSetup.Tests -c Release -p:NuGetAudit=false -- --bootstrap $target $quick $tag $origin
                if ($LASTEXITCODE) { throw 'Download plan mismatch.' }
                $stubHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
                [IO.File]::AppendAllText((Join-Path $OutDir 'SHA256SUMS.txt'), "$stubHash  $starter`n", [Text.Encoding]::ASCII)
                $assets += $starter
            }
        }
    }
    $files = Get-ChildItem $OutDir -File -Force
    if ($files.Count -ne ($assets.Count + 1) -or (Compare-Object ($assets + 'SHA256SUMS.txt') $files.Name)) {
        throw 'Unexpected release assets.'
    }
    $manifest = Get-Content (Join-Path $OutDir 'SHA256SUMS.txt')
    foreach ($asset in $assets) {
        $hash = (Get-FileHash (Join-Path $OutDir $asset) -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($manifest -notcontains "$hash  $asset") { throw "Digest mismatch for $asset" }
    }
    Copy-Item -LiteralPath 'docs/TESTER-START.md' -Destination $OutDir
    Copy-Item -LiteralPath 'docs/SERVER-OPERATIONS.md' -Destination $OutDir
    Copy-Item -LiteralPath 'docs/OFFLINE-VERSIONS.md' -Destination $OutDir
    Write-Host "Verified $($assets.Count) distribution files and SHA-256 checksums."
}
finally {
    Pop-Location
    # CreateTempSubdirectory creates a fresh directory used by this process only.
    $tmp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
    if ([IO.Path]::GetDirectoryName($stage) -eq $tmp -and
        [IO.Path]::GetFileName($stage).StartsWith('solostone-platform-') -and
        (Test-Path -LiteralPath $stage -PathType Container) -and !(Get-Item -LiteralPath $stage -Force).LinkType) {
        Remove-Item -LiteralPath $stage -Force -Recurse
    }
}
