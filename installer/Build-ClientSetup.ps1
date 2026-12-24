#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [ValidateSet('player','sandbox','play')][string]$Role = 'player',
    [string]$Endpoint,
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path -LiteralPath $Directory).Path
$label = if ($Role -eq 'player') { 'Player' } else { 'Sandbox' }
$file = if ($Role -eq 'player') { 'SoloStone-Players-win-x64.zip' } else { 'SoloStone-Sandbox-win-x64.zip' }
$name = if ($Role -eq 'play') { 'SoloStone-Play.exe' } else { "SoloStone-$label-Setup.exe" }
$archive = Join-Path $dir $file
$digests = Join-Path $dir 'SHA256SUMS.txt'
if (Test-Path -LiteralPath (Join-Path $dir $name)) { throw 'Choose a fresh package directory.' }
$inputHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -LiteralPath $digests) -notcontains "$inputHash  $file") { throw 'Input ZIP does not match SHA256SUMS.txt.' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ('solostone-setup-' + [Guid]::NewGuid().ToString('N'))
$project = Join-Path $PSScriptRoot 'SoloStone.ClientSetup/SoloStone.ClientSetup.csproj'
$extra = @()
if ($Role -eq 'play') {
    if ($Endpoint -cnotmatch '^((?:[0-9]{1,3}\.){3}[0-9]{1,3}):([1-9][0-9]{0,4})$') {
        throw 'Provide the private IPv4 match endpoint for the one-click package.'
    }
    $ip = [ipaddress]::Parse($Matches[1])
    $port = [int]$Matches[2]
    $b = $ip.GetAddressBytes()
    if ($ip.ToString() -ne $Matches[1] -or $port -gt 65535 -or !(
        $ip.ToString() -eq '127.0.0.1' -or $b[0] -eq 10 -or ($b[0] -eq 192 -and $b[1] -eq 168) -or
        ($b[0] -eq 172 -and $b[1] -ge 16 -and $b[1] -le 31))) { throw 'Private IPv4 and valid port required.' }
    $players = Join-Path $dir 'SoloStone-Players-win-x64.zip'
    $playersHash = (Get-FileHash -LiteralPath $players -Algorithm SHA256).Hash.ToLowerInvariant()
    if ((Get-Content -LiteralPath $digests) -notcontains "$playersHash  SoloStone-Players-win-x64.zip") {
        throw 'Unverified player runtime.'
    }
    [void][IO.Directory]::CreateDirectory($stage)
    $addressFile = Join-Path $stage 'public-endpoint.txt'
    [IO.File]::WriteAllText($addressFile, $Endpoint, [Text.Encoding]::ASCII)
    # Reuse the player's self-contained Windows runtime. Only the practice entry point and
    # the loopback-only host assembly are extra. The separate network-only player stays unchanged.
    $projectRoot = Split-Path -Parent $PSScriptRoot
    $practiceRoot = Join-Path $stage 'practice'
    $practiceProject = Join-Path $projectRoot 'server/src/SoloStone.LocalPlay/SoloStone.LocalPlay.csproj'
    & $Dotnet publish $practiceProject -c Release -r win-x64 --self-contained true `
        --artifacts-path (Join-Path $stage 'practice-build') -o $practiceRoot -p:NuGetAudit=false `
        -p:DebugType=none -p:DebugSymbols=false --nologo -v:q -clp:ErrorsOnly
    if ($LASTEXITCODE) { throw 'Practice runtime build failed.' }
    $parts = @('SoloStone.LocalPlay.exe','SoloStone.LocalPlay.dll','SoloStone.LocalPlay.runtimeconfig.json',
        'SoloStone.LocalPlay.deps.json','SoloStone.Server.Host.dll')
    $overlay = Join-Path $stage 'SoloStone.Practice.zip'
    $baseZip = [IO.Compression.ZipFile]::OpenRead($players)
    $drill = [IO.Compression.ZipFile]::Open($overlay, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($part in $parts) {
            if ($baseZip.GetEntry("player/$part")) { throw 'Unexpected practice runtime in standalone player.' }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($drill, (Join-Path $practiceRoot $part), "player/$part")
        }
        foreach ($shared in 'SoloStone.MatchLab.dll','SoloStone.Server.Core.dll','SoloStone.Server.Rules.dll',
            'SoloStone.Server.Protocol.dll','SabberStoneCore.dll','coreclr.dll','System.Windows.Forms.dll') {
            $stream = $baseZip.GetEntry("player/$shared").Open()
            try { $expected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ((Get-FileHash -LiteralPath (Join-Path $practiceRoot $shared)).Hash -ne $expected) {
                throw "Mismatched shared practice dependency $shared"
            }
        }
    } finally { $baseZip.Dispose(); $drill.Dispose() }
    $extra = @("-p:PlayBundle=$players", "-p:PlayEndpoint=$addressFile", "-p:PracticeBundle=$overlay")
}
& $Dotnet build $project -c Release --artifacts-path $stage -p:SetupRole=$Role "-p:SetupBundle=$archive" @extra -p:NuGetAudit=false --nologo -v:q
if ($LASTEXITCODE) { throw 'Installer build failed.' }
$built = @(Get-ChildItem -LiteralPath (Join-Path $stage 'bin') -File -Recurse -Filter $name)
if ($built.Count -ne 1) { throw 'Installer output missing or ambiguous.' }
if ($IsWindows) {
    $proc = Start-Process -FilePath $built[0].FullName -ArgumentList '--self-test' -PassThru -Wait -WindowStyle Hidden
    if ($proc.ExitCode) { throw 'Embedded client installation check failed.' }
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $inputHash) { throw 'The input changed during packaging.' }
$path = Join-Path $dir $name
[IO.File]::Copy($built[0].FullName, $path, $false)
$hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::AppendAllText($digests, "$hash  $name`n", [Text.Encoding]::ASCII)
Write-Output "Built $name"
