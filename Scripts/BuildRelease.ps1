param([switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$props = ([xml](Get-Content "$root/Version.props" -Raw)).Project.PropertyGroup
$v = [version]$props.ToolboxVersion
$channel = if ([bool]::Parse($props.ToolboxIsBeta)) { "Beta-$($v.Build)" } else { "Release" }
$tag = "v$($v.Major).$($v.Minor)-$channel"
$out = "$root/.Build/Publish/$tag"
$packages = "$root/.Build/Package"
$extra = @(if ($NoRestore) { '--no-restore' })
Push-Location $root
try {
    dotnet publish Src/Launcher/Launcher.csproj -c Release -o $out @extra
    if ($LASTEXITCODE -ne 0) { throw '发布程序失败' }
    New-Item -ItemType Directory -Force $packages | Out-Null
    Compress-Archive -LiteralPath "$out/KairosoftGameToolbox.exe" -DestinationPath "$packages/KairosoftGameToolbox-$tag-win-x64.zip" -Force
} finally {
    Pop-Location
}
