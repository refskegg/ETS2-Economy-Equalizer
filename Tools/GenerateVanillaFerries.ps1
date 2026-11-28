param(
    [string[]]$DefRoots = @(".\def"),
    [string]$OutputPath = ".\Data\vanilla_ferries.json"
)

$ErrorActionPreference = "Stop"

$fallbackPortNames = @{
    "gedser"       = "Gedser"
    "trelleborg"   = "Trelleborg"
    "roscoff"      = "Roscoff"
    "tunnel_c"     = "Calais (Eurotunnel)"
    "tunnel_d"     = "Folkestone (Eurotunnel)"
    "travemunde_p" = "Travemünde"
}

function Normalize-PortName([string]$name) {
    if ([string]::IsNullOrWhiteSpace($name)) { return "" }
    $cleaned = $name.Trim().Replace("TravemÃ¼nde", "Travemünde").Replace("Ã¼", "ü").Replace("Ã¤", "ä").Replace("Ã¶", "ö").Replace("ÃŸ", "ß")
    if ($cleaned.Contains("@@")) {
        $textInfo = [System.Globalization.CultureInfo]::InvariantCulture.TextInfo
        $cleaned = [regex]::Replace($cleaned, '@@([^@]+)@@', {
            param($m)
            $inner = ($m.Groups[1].Value -replace '_', ' ').Trim()
            $inner = [regex]::Replace($inner, '\s+', ' ')
            if ([string]::IsNullOrEmpty($inner)) { return "" }
            return $textInfo.ToTitleCase($inner.ToLowerInvariant())
        })
        if ($cleaned.Contains("@@")) {
            $cleaned = ($cleaned.Replace("@@", "") -replace '_', ' ').Trim()
            $cleaned = [regex]::Replace($cleaned, '\s+', ' ')
            if (-not [string]::IsNullOrEmpty($cleaned)) {
                $cleaned = $textInfo.ToTitleCase($cleaned.ToLowerInvariant())
            }
        }
    }
    return ([regex]::Replace($cleaned, '\s+', ' ')).Trim()
}

function Format-PortIdFallback([string]$portId) {
    if ($fallbackPortNames.ContainsKey($portId.ToLowerInvariant())) {
        return $fallbackPortNames[$portId.ToLowerInvariant()]
    }
    $clean = $portId -replace "_", " "
    return (Get-Culture).TextInfo.ToTitleCase($clean.ToLowerInvariant())
}

$ports = @{}

# Pass 1: Scan port definitions
foreach ($root in $DefRoots) {
    $ferryDir = Join-Path $root "ferry"
    if (-not (Test-Path $ferryDir)) { continue }

    $portFiles = Get-ChildItem -Path $ferryDir -File | Where-Object { $_.Extension -in ".sui", ".sii" }
    foreach ($file in $portFiles) {
        $text = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
        $idMatch = [regex]::Match($text, 'ferry_data\s*:\s*ferry\.([a-zA-Z0-9_]+)')
        if (-not $idMatch.Success) { continue }

        $portId = $idMatch.Groups[1].Value.ToLowerInvariant()
        $nameMatch = [regex]::Match($text, 'ferry_name\s*:\s*"([^"]+)"')
        $typeMatch = [regex]::Match($text, 'transport_type\s*:\s*"?([a-zA-Z0-9_]+)"?')

        $portName = if ($nameMatch.Success) { Normalize-PortName $nameMatch.Groups[1].Value } else { Format-PortIdFallback $portId }
        if ($portId -eq "tunnel_c" -and $portName -eq "Calais") { $portName = "Calais (Eurotunnel)" }
        if ($portId -eq "tunnel_d" -and $portName -eq "Folkestone") { $portName = "Folkestone (Eurotunnel)" }

        $transportType = if ($typeMatch.Success) { $typeMatch.Groups[1].Value.ToLowerInvariant() } else { "ferry" }

        $ports[$portId] = @{
            Name = $portName
            Type = $transportType
        }
    }
}

$connectionsById = @{}

# Pass 2: Scan ferry connections
foreach ($root in $DefRoots) {
    $resolvedRoot = (Resolve-Path $root).Path
    $connDir = Join-Path $resolvedRoot "ferry\connection"
    if (-not (Test-Path $connDir)) { continue }

    $connFiles = Get-ChildItem -Path $connDir -File | Where-Object { $_.Extension -in ".sii", ".sui" }
    foreach ($file in $connFiles) {
        $rawContent = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
        $relToRoot = $file.FullName.Substring($resolvedRoot.Length).TrimStart('\', '/').Replace('\', '/')
        $relativePath = "def/$relToRoot"

        $blockMatches = [regex]::Matches($rawContent, 'ferry_connection\s*:\s*(?<id>[a-zA-Z0-9_.]+)\s*\{(?<body>[^}]*)\}')
        foreach ($bm in $blockMatches) {
            $id = $bm.Groups["id"].Value
            $body = $bm.Groups["body"].Value

            $parts = $id.Split('.')
            $fromId = if ($parts.Length -ge 2) { $parts[1].ToLowerInvariant() } else { "" }
            $toId = if ($parts.Length -ge 3) { $parts[2].ToLowerInvariant() } else { "" }

            $fromName = if ($ports.ContainsKey($fromId)) { $ports[$fromId].Name } else { Format-PortIdFallback $fromId }
            $toName = if ($ports.ContainsKey($toId)) { $ports[$toId].Name } else { Format-PortIdFallback $toId }

            $isTrain = ($ports.ContainsKey($fromId) -and $ports[$fromId].Type -eq "train") -or
                       ($ports.ContainsKey($toId) -and $ports[$toId].Type -eq "train") -or
                       ($id -match "tunnel|train|shuttle")
            $connType = if ($isTrain) { "train" } else { "ferry" }

            $priceMatch = [regex]::Match($body, '(?m)^[ \t]*price:\s*([0-9]+)')
            $priceBusMatch = [regex]::Match($body, '(?m)^[ \t]*price_bus:\s*([0-9]+)')
            $timeMatch = [regex]::Match($body, '(?m)^[ \t]*time:\s*([0-9]+)')
            $distMatch = [regex]::Match($body, '(?m)^[ \t]*distance:\s*([0-9]+)')

            $price = if ($priceMatch.Success) { [int]$priceMatch.Groups[1].Value } else { 0 }
            $priceBus = if ($priceBusMatch.Success) { [int]$priceBusMatch.Groups[1].Value } else { $null }
            $time = if ($timeMatch.Success) { [int]$timeMatch.Groups[1].Value } else { 1 }
            $distance = if ($distMatch.Success) { [int]$distMatch.Groups[1].Value } else { 0 }

            $entry = [ordered]@{
                id              = $id
                relativePath    = $relativePath
                from            = $fromName
                to              = $toName
                fromId          = $fromId
                toId            = $toId
                type            = $connType
                vanillaPrice    = $price
                vanillaPriceBus = $priceBus
                vanillaTime     = $time
                vanillaDistance = $distance
                source          = "Vanilla"
                rawContent      = $rawContent
            }

            $connectionsById[$id.ToLowerInvariant()] = $entry
        }
    }
}

$sorted = $connectionsById.Values | Sort-Object -Property @{Expression = { $_.from }}, @{Expression = { $_.to }}
$outDir = Split-Path -Parent $OutputPath
if ($outDir -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$json = ConvertTo-Json -InputObject @($sorted) -Depth 5
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($OutputPath, $json, $utf8NoBom)

Write-Host "Generated $($sorted.Count) vanilla ferry/train connections -> $OutputPath"
