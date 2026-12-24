# Windows PowerShell 5.1 with the .NET Framework loader. Only use a matching local client.
# Feed the same numeric inputs to the actual client's public serializer. Neither the clipboard nor
# player profiles are read. The output contains aggregate evidence only.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Client,
    [Parameter(Mandatory)] [string]$Vectors
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Run with Windows PowerShell 5.1.' }
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../installer/tested-client.json') -Raw | ConvertFrom-Json
foreach ($item in $manifest.files.PSObject.Properties) {
    $file = Get-Item -LiteralPath (Join-Path $Client $item.Name)
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint -or (Get-FileHash $file.FullName).Hash -ne $item.Value) {
        throw 'Not the expected local game build.'
    }
}
$source = Get-Item -LiteralPath $Vectors
if ($source.Length -gt 8MB -or $source.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Invalid vector file.' }
$rows = Get-Content -LiteralPath $source.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
if ($rows.Count -lt 4 -or $rows.Count -gt 5000) { throw 'Unexpected deck count.' }
$types = [Reflection.Assembly]::LoadFrom((Join-Path $Client 'Hearthstone_Data/Managed/Assembly-CSharp.dll'))
$share = $types.GetType('ShareableDeck', $true)
$contents = $share.GetProperty('DeckContents').PropertyType
$main = $contents.GetProperty('Cards').PropertyType.GetGenericArguments()[0]
$board = $contents.GetProperty('SideboardCards').PropertyType.GetGenericArguments()[0]
$definition = $main.GetProperty('Def').PropertyType
$format = $share.GetProperty('FormatType').PropertyType
$make = $share.GetConstructor(@([string], [int], $contents, $format, [bool]))
$count = 0
$sideboards = 0
foreach ($row in $rows) {
    if ($row.format -notin 1,2,3 -or $row.hero -le 0 -or $row.cards.Count -notin 1..40 -or $row.side.Count -gt 12) {
        throw "Invalid input at row $count."
    }
    $data = [Activator]::CreateInstance($contents)
    foreach ($item in $row.cards) {
        $ref = [Activator]::CreateInstance($definition)
        $ref.Asset = [int]$item[0]
        $card = [Activator]::CreateInstance($main)
        $card.Def = $ref
        $card.Qty = [int]$item[1]
        $data.Cards.Add($card)
    }
    foreach ($item in $row.side) {
        $ref = [Activator]::CreateInstance($definition)
        $ref.Asset = [int]$item[0]
        $card = [Activator]::CreateInstance($board)
        $card.Def = $ref
        $card.Qty = [int]$item[1]
        $card.LinkedCardDbId = [int]$item[2]
        $data.SideboardCards.Add($card)
    }
    if ($row.side.Count) { $sideboards++ }
    $deck = $make.Invoke(@('Compatibility', [int]$row.hero, $data, [Enum]::ToObject($format, [int]$row.format), $false))
    $actual = $deck.Serialize($false)
    if ([string]::IsNullOrEmpty($actual) -or $row.code -cne $actual) {
        throw "Client did not emit the same bytes at row $count."
    }
    $count++
}
Write-Output "DECKSTRINGS_OK client=$($manifest.version).$($manifest.build) rows=$count sideboard_rows=$sideboards"
$rows | Group-Object label | ForEach-Object { Write-Output "$($_.Name) $($_.Count)" }
