# The owner provides a local version folder. Never fetch a client, print logs or export this folder.
[CmdletBinding()]
param(
    [ValidateSet('Verify', 'Prepare', 'Smoke', 'Smoke-Unlocked')]
    [string]$Mode = 'Verify',
    [string]$Kit = $env:SOLOSTONE_PRIVATE_KIT
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Kit) -or ![IO.Path]::IsPathFullyQualified($Kit) -or $Kit -match '^[\\/]{2}') {
    throw 'Choose a local, absolute SOLOSTONE_PRIVATE_KIT folder outside the checkout.'
}
$dir = Get-Item -LiteralPath $Kit -Force
$checkout = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$rel = [IO.Path]::GetRelativePath($checkout, $dir.FullName)
if (!$dir.PSIsContainer -or !([IO.Path]::IsPathFullyQualified($rel) -or $rel.StartsWith('..' + [IO.Path]::DirectorySeparatorChar))) {
    throw 'Private kit in checkout refused.'
}
for ($p = $dir; $null -ne $p; $p = $p.Parent) {
    if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked kit location refused.' }
}
$archive = @(Get-ChildItem -LiteralPath $dir.FullName -Force -File -Filter 'SoloStone-Private-*.vault.zip')
$program = Join-Path $dir.FullName 'SoloStone-Private.exe'
$files = @($program, "$program.config")
if ($archive.Count -eq 0 -and $dir.Parent.Name -eq 'editions' -and $dir.Parent.Parent) {
    $files += @((Join-Path $dir.FullName 'kit.json'), (Join-Path $dir.FullName 'manifest.json'),
        (Join-Path $dir.Parent.Parent.FullName 'manifest.json'))
} elseif ($archive.Count -eq 1 -and !(Test-Path -LiteralPath (Join-Path $dir.FullName 'kit.json'))) {
    $files += @($archive[0].FullName, ($archive[0].FullName + '.sha256'))
} else {
    throw 'Select the outer folder for one version or a program-only edition.'
}
foreach ($path in $files) {
    $item = Get-Item -LiteralPath $path -Force
    if ($item.PSIsContainer -or $item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'An input is not an ordinary file.'
    }
}
if ($Mode -ne 'Verify' -and !$IsWindows) { throw 'Prepare and Smoke require Windows.' }
if ($Mode -like 'Smoke*' -and (![Environment]::UserInteractive -or (Get-Process -Id $PID).SessionId -eq 0)) {
    throw 'Use an interactive Windows desktop for real UI smoke tests.'
}
$expected = @{
    Verify = '^PRIVATE_SOURCE_OK client=[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+ files=[1-9][0-9]* bytes=[1-9][0-9]*$'
    Prepare = '^PRIVATE_SETUP_OK fresh=(true|false)$'
    Smoke = '^PRIVATE_E2E_OK stage=save-picker responsive=true fresh=true closed=true$'
    'Smoke-Unlocked' = '^PRIVATE_E2E_OK stage=unlocked-home responsive=true fresh=true closed=true$'
}
$arg = '--' + $Mode.ToLowerInvariant()
# Keep the one Windows argument in an array. Splatting a scalar string sends separate characters.
if ($IsWindows) {
    $command = $program
    $arguments = @($arg)
} else {
    $command = 'mono'
    $arguments = @($program, $arg)
}
$confirmed = $false
& $command @arguments 2>&1 | ForEach-Object {
    $line = "$_".Trim()
    if ($line -cmatch $expected[$Mode]) { $confirmed = $true }
    if ($line -cmatch '^PRIVATE_(EXTRACT|SOURCE|SETUP|CLIENT|E2E)_OK [a-zA-Z0-9= .-]+$') {
        Write-Output $line
    }
}
if ($LASTEXITCODE -ne 0 -or !$confirmed) {
    throw "Private $Mode failed (exit $LASTEXITCODE, confirmed=$confirmed). Inspect the local kit and its reports."
}
Write-Output "PASS private $Mode"
