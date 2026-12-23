# Downloads photo-scanned PBR texture sets from ambientCG (https://ambientcg.com, all CC0) and
# unpacks each into Library/PhotoRaw/<Name>/. Afterwards Unity packs them for the Standard shader
# (Nachtwache.EditorTools.PhotoTextures.Run). Usually called via:  .\Tools\Unity\run-unity.ps1 textures
#   -Force   download again even if a set is already there
param([switch]$Force)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest is very slow with the progress bar
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$raw = Join-Path $project 'Library\PhotoRaw'
New-Item -ItemType Directory -Force $raw | Out-Null
$api = 'https://ambientcg.com/api/v2/full_json'
$ua = @{ 'User-Agent' = 'Nachtwache-TextureFetcher/1.0' }

# Name used by the game -> preferred ambientCG ids (first that exists wins) -> search words if none exists.
# Names must match PhotoTextures.Names and Gfx.PhotoFor.
$sets = [ordered]@{
    'WoodFloor' = @(@('WoodFloor041', 'WoodFloor051', 'WoodFloor043'), 'wood floor')
    'Bricks'    = @(@('Bricks076', 'Bricks090', 'Bricks059'), 'old bricks')
    'Rock'      = @(@('Rock030', 'Rock035', 'Rock028'), 'rock wall')
    'Plaster'   = @(@('Plaster001', 'Plaster003', 'Plaster002'), 'plaster')
    'Tiles'     = @(@('Tiles101', 'Tiles074', 'Tiles093'), 'floor tiles')
    'Wood'      = @(@('Wood049', 'Wood066', 'Wood051'), 'wood')
    'Fabric'    = @(@('Fabric030', 'Fabric026', 'Fabric048'), 'fabric')
    'Rust'      = @(@('Rust004', 'Metal049A', 'Rust001'), 'rusty metal')
}

$credits = @('Photo textures from ambientCG (https://ambientcg.com), licensed CC0 1.0 Universal.', '')
$failed = 0
foreach ($name in $sets.Keys) {
    $dir = Join-Path $raw $name
    $ids = $sets[$name][0]; $query = $sets[$name][1]
    if (-not $Force -and (Test-Path (Join-Path $dir 'id.txt'))) {
        $id = Get-Content (Join-Path $dir 'id.txt')
        "$name : schon da ($id)"
        $credits += "${name}: $id (https://ambientcg.com/view?id=$id)"
        continue
    }
    try {
        $json = (Invoke-WebRequest -UseBasicParsing -Headers $ua "${api}?id=$($ids -join ',')&include=downloadData").Content
        $id = $null
        foreach ($c in $ids) { if ($json -match ('"' + $c + '"')) { $id = $c; break } }
        if (-not $id) {
            $q = [uri]::EscapeDataString($query)
            $json = (Invoke-WebRequest -UseBasicParsing -Headers $ua "${api}?q=$q&type=Material&sort=Popular&limit=1&include=downloadData").Content
            if ($json -match '"assetId"\s*:\s*"([A-Za-z0-9_]+)"') { $id = $Matches[1] } else { throw 'kein passendes Material gefunden' }
        }
        $url = $null
        foreach ($m in [regex]::Matches($json, '"downloadLink"\s*:\s*"([^"]+)"')) {
            $link = $m.Groups[1].Value.Replace('\/', '/')
            if ($link -like "*${id}_2K-JPG*") { $url = $link; break }
        }
        if (-not $url) { $url = "https://ambientcg.com/get?file=${id}_2K-JPG.zip" }
        "$name : $id <- $url"
        $zip = Join-Path $raw "$name.zip"
        Invoke-WebRequest -UseBasicParsing -Headers $ua $url -OutFile $zip
        if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
        Expand-Archive -Path $zip -DestinationPath $dir -Force
        Remove-Item $zip
        Set-Content (Join-Path $dir 'id.txt') $id
        $credits += "${name}: $id (https://ambientcg.com/view?id=$id)"
    }
    catch {
        "$name : FEHLER $($_.Exception.Message)"
        $failed++
    }
}
Set-Content (Join-Path $raw 'CREDITS.txt') $credits
if ($failed -gt 0) { "Fehlgeschlagen: $failed Sets"; exit 1 }
"Alle Sets in $raw"
exit 0
