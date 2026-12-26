param([Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$Revision)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$toolbox = ([xml](Get-Content "$root/Version.props" -Raw)).Project.PropertyGroup.ToolboxVersion
$version = "$toolbox.$Revision"
$folder = "$root/Mods/Packages/3905010"
$index = "$folder/latest.json"
$zip = "$folder/GrandGourmet-$version.zip"
$dll = "$root/.Build/Output/GrandGourmet/Release/net6.0/KairoMods.GrandGourmet.dll"
if (Test-Path -LiteralPath $zip) { throw "模组 $version 已发布，不能覆盖。" }
if (Test-Path -LiteralPath $index) {
    $previous = (Get-Content $index -Raw | ConvertFrom-Json).Version
    $prefix, $number = $previous -split '\.(?=\d+$)'
    if ([version]$prefix -gt [version]$toolbox -or ($prefix -eq $toolbox -and $Revision -le [int]$number)) {
        throw "新版本必须高于 $previous。"
    }
}
$product = (Get-Item -LiteralPath $dll).VersionInfo.ProductVersion
if ($product -ne $version) { throw "当前 DLL 版本为 $product，请先使用 -p:ModRevision=$Revision 编译。" }
New-Item -ItemType Directory -Force -Path $folder | Out-Null
Compress-Archive -LiteralPath $dll -DestinationPath $zip
[ordered]@{ Plugin = 'GrandGourmet'; Executable = 'OPGG'; Version = $version; Sha256 = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash } |
    ConvertTo-Json | Set-Content -LiteralPath $index -Encoding utf8
Write-Output $zip
