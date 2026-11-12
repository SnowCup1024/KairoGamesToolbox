[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$GameFolder,
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$RuntimeDirectory,
    [string]$DefinitionsRoot = (Join-Path $PSScriptRoot '../Mods/Games')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
function ChildPath([string]$Root, [string]$Relative) {
    $boundary = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $path = [IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if (-not $path.StartsWith($boundary, [StringComparison]::OrdinalIgnoreCase)) { throw "Path outside root: $Relative" }
    return $path
}
$gameRoot = ChildPath $DefinitionsRoot $GameFolder
$definitionPath = Join-Path $gameRoot 'definition.json'
$definition = Get-Content -LiteralPath $definitionPath -Raw | ConvertFrom-Json
$build = Get-Content -LiteralPath (Join-Path $gameRoot 'build.json') -Raw | ConvertFrom-Json
if ($definition.gameFolder -cne $GameFolder) { throw 'Game folder mismatch' }
if (@($build.projects).Count -eq 0 -or @($build.artifacts).Count -eq 0) { throw 'Build requires projects and artifacts' }
$validator = ChildPath $gameRoot $build.validator
foreach ($target in $definition.targets) {
    $path = ChildPath $GameDirectory $target.path
    if ((Get-FileHash -LiteralPath $path).Hash -ne $target.sha256) { throw "Game fingerprint changed: $($target.path)" }
}
& $validator -Phase BeforeBuild -GameDirectory $GameDirectory -RuntimeDirectory $RuntimeDirectory -DefinitionPath $definitionPath
$outputs = @{}
foreach ($relative in $build.projects) {
    $project = ChildPath $gameRoot $relative
    & dotnet build $project -c Release "-p:GameDirectory=$GameDirectory" "-p:RuntimeDirectory=$RuntimeDirectory"
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $relative" }
    $output = & dotnet msbuild $project -getProperty:TargetPath -p:Configuration=Release "-p:GameDirectory=$GameDirectory" "-p:RuntimeDirectory=$RuntimeDirectory"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $output -PathType Leaf)) { throw 'Missing project output' }
    $outputs[$relative] = Split-Path $output
}
& $validator -Phase AfterBuild -GameDirectory $GameDirectory -RuntimeDirectory $RuntimeDirectory -DefinitionPath $definitionPath
$files = @()
$copies = @()
foreach ($artifact in $build.artifacts) {
    if (-not $outputs.ContainsKey($artifact.project)) { throw 'Artifact references unknown project' }
    $source = ChildPath $outputs[$artifact.project] $artifact.file
    $destination = ChildPath (Join-Path $gameRoot 'Payload') $artifact.path
    if (@($files | ForEach-Object { $_.path }) -contains $artifact.path) { throw 'Duplicate payload path' }
    $files += [pscustomobject]@{path=$artifact.path;sha256=(Get-FileHash -LiteralPath $source).Hash}
    $copies += [pscustomobject]@{source=$source;destination=$destination}
}
foreach ($copy in $copies) {
    New-Item -ItemType Directory -Force (Split-Path $copy.destination) | Out-Null
    Copy-Item -LiteralPath $copy.source -Destination $copy.destination -Force
}
$definition.files = $files
$temporary = $definitionPath + '.tmp'
try {
    $definition | ConvertTo-Json -Depth 32 | Set-Content -LiteralPath $temporary -Encoding utf8
    Move-Item -LiteralPath $temporary -Destination $definitionPath -Force
} finally { if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary } }
Write-Output "Built $GameFolder; updated $($files.Count) payload hashes."
