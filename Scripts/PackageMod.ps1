param(
    [Parameter(Mandatory)][ValidateSet('GrandGourmet', 'Skyship', 'DemonCastle', 'Dorayaki', 'HotSprings', 'FashionMall', 'ProWrestler', 'HeianCity', 'SkatingRink', 'Cavern', 'Heropolis', 'FinalFrontier', 'Convenience', 'DreamTown', 'JumboAirport', 'ForestGolf', 'WildPark', 'TVStudio', 'SilverScreen', 'DungeonVillage2', 'ZooPark', 'DreamPark', 'HighSea', 'TropicalResort', 'CafeMaster', 'PocketAcademy3', 'BizBuilder', 'Pyraplex', 'PocketHarvest', 'BurgerBistro', 'MegaMall2', 'BoxingGym', 'Kairobotica', 'BitFarm', 'HotSprings2', 'TennisClub', 'Basketball', 'WorldCruise', 'MarchMillion', 'ForestCamp', 'ShinySki', 'GameDev', 'PocketLeague')][string]$Game,
    [Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$Revision
)
$plugin, $appId, $executable, $runtime = switch ($Game) {
    'GrandGourmet' { 'GrandGourmet', 3905010, 'OPGG', 'IL2CPP' }
    'Skyship' { 'Skyship', 4424950, 'KairoGames', 'IL2CPP' }
    'DemonCastle' { 'DemonCastle', 4212210, 'KairoGames', 'Mono' }
    'Dorayaki' { 'Dorayaki', 2934180, 'KairoGames', 'IL2CPP' }
    'HotSprings' { 'HotSprings', 1823710, 'KairoGames', 'IL2CPP' }
    'FashionMall' { 'FashionMall', 5282060, 'KairoGames', 'IL2CPP' }
    'ProWrestler' { 'ProWrestler', 3334710, 'KairoGames', 'IL2CPP' }
    'HeianCity' { 'HeianCity', 3132250, 'KairoGames', 'IL2CPP' }
    'SkatingRink' { 'SkatingRink', 3601190, 'KairoGames', 'IL2CPP' }
    'Cavern' { 'Cavern', 2848360, 'KairoGames', 'IL2CPP' }
    'Heropolis' { 'Heropolis', 3042830, 'KairoGames', 'IL2CPP' }
    'FinalFrontier' { 'FinalFrontier', 3936590, 'KairoGames', 'IL2CPP' }
    'Convenience' { 'Convenience', 2119650, 'KairoGames', 'IL2CPP' }
    'DreamTown' { 'DreamTown', 2488340, 'KairoGames', 'IL2CPP' }
    'JumboAirport' { 'JumboAirport', 2191480, 'KairoGames', 'IL2CPP' }
    'ForestGolf' { 'ForestGolf', 2119670, 'KairoGames', 'IL2CPP' }
    'WildPark' { 'WildPark', 2072430, 'KairoGames', 'IL2CPP' }
    'TVStudio' { 'TVStudio', 2732020, 'KairoGames', 'IL2CPP' }
    'SilverScreen' { 'SilverScreen', 2101290, 'KairoGames', 'IL2CPP' }
    'DungeonVillage2' { 'DungeonVillage2', 1983710, 'KairoGames', 'IL2CPP' }
    'ZooPark' { 'ZooPark', 2437690, 'KairoGames', 'IL2CPP' }
    'DreamPark' { 'DreamPark', 2119660, 'KairoGames', 'IL2CPP' }
    'HighSea' { 'HighSea', 2431880, 'KairoGames', 'IL2CPP' }
    'TropicalResort' { 'TropicalResort', 2119680, 'KairoGames', 'IL2CPP' }
    'CafeMaster' { 'CafeMaster', 2427100, 'KairoGames', 'IL2CPP' }
    'PocketAcademy3' { 'PocketAcademy3', 2191490, 'KairoGames', 'IL2CPP' }
    'BizBuilder' { 'BizBuilder', 2102480, 'KairoGames', 'IL2CPP' }
    'Pyraplex' { 'Pyraplex', 2101280, 'KairoGames', 'IL2CPP' }
    'PocketHarvest' { 'PocketHarvest', 2019380, 'KairoGames', 'IL2CPP' }
    'BurgerBistro' { 'BurgerBistro', 1933990, 'KairoGames', 'IL2CPP' }
    'MegaMall2' { 'MegaMall2', 1983700, 'KairoGames', 'IL2CPP' }
    'BoxingGym' { 'BoxingGym', 1947950, 'KairoGames', 'IL2CPP' }
    'Kairobotica' { 'Kairobotica', 2072150, 'KairoGames', 'IL2CPP' }
    'BitFarm' { 'BitFarm', 2074810, 'KairoGames', 'IL2CPP' }
    'HotSprings2' { 'HotSprings2', 2089450, 'KairoGames', 'IL2CPP' }
    'TennisClub' { 'TennisClub', 2054810, 'KairoGames', 'IL2CPP' }
    'Basketball' { 'Basketball', 2102490, 'KairoGames', 'IL2CPP' }
    'WorldCruise' { 'WorldCruise', 2019360, 'KairoGames', 'IL2CPP' }
    'MarchMillion' { 'MarchMillion', 1952160, 'KairoGames', 'IL2CPP' }
    'ForestCamp' { 'ForestCamp', 1983690, 'KairoGames', 'IL2CPP' }
    'ShinySki' { 'ShinySki', 2072170, 'KairoGames', 'IL2CPP' }
    'GameDev' { 'GameDev', 1847240, 'KairoGames', 'IL2CPP' }
    'PocketLeague' { 'PocketLeague', 1923690, 'KairoGames', 'IL2CPP' }
}
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$toolbox = ([xml](Get-Content "$root/Version.props" -Raw)).Project.PropertyGroup.ToolboxVersion
$version = "$toolbox.$Revision"
$folder = "$root/Mods/Packages/$appId"
$archive = "$root/Mods/Archive/$appId"
$index = "$folder/latest.json"
$zip = "$folder/$plugin-$version.zip"
$framework = if ($runtime -eq 'Mono') { 'netstandard2.1' } else { 'net6.0' }
$dll = "$root/.Build/Output/$plugin/Release/$framework/KairoMods.$plugin.dll"
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath "$archive/$plugin-$version.zip")) { throw "模组 $version 已发布，不能覆盖。" }
$priorZip = $null
if (Test-Path -LiteralPath $index) {
    $previous = (Get-Content $index -Raw | ConvertFrom-Json).Version
    if ($previous -notmatch '^([0-9]+\.){4}[0-9]+$') { throw "已有模组版本号无效。" }
    $priorZip = "$folder/$plugin-$previous.zip"
    if (!(Test-Path -LiteralPath $priorZip -PathType Leaf) -or (Test-Path -LiteralPath "$archive/$plugin-$previous.zip")) {
        throw "无法归档 $previous，请核对发布和归档目录。"
    }
    $prefix, $number = $previous -split '\.(?=\d+$)'
    if ([version]$prefix -gt [version]$toolbox -or ($prefix -eq $toolbox -and $Revision -le [int]$number)) {
        throw "新版本必须高于 $previous。"
    }
}
$product = (Get-Item -LiteralPath $dll).VersionInfo.ProductVersion
if ($product -ne $version) { throw "当前 DLL 版本为 $product，请先使用 -p:ModRevision=$Revision 编译。" }
New-Item -ItemType Directory -Force -Path $folder | Out-Null
Compress-Archive -LiteralPath $dll -DestinationPath $zip
[ordered]@{ Plugin = $plugin; Executable = $executable; Runtime = $runtime; Version = $version; Sha256 = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash } |
    ConvertTo-Json | Set-Content -LiteralPath $index -Encoding utf8
if ($priorZip) {
    New-Item -ItemType Directory -Force -Path $archive | Out-Null
    Move-Item -LiteralPath $priorZip -Destination $archive
}
Write-Output $zip
