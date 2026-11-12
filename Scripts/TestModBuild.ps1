[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$testsRoot = Join-Path $root '.Build/Tests'
$caseRoot = Join-Path $testsRoot ('ModBuild-' + [guid]::NewGuid().ToString('N'))
$game = Join-Path $caseRoot 'Games/Fixture'
New-Item -ItemType Directory -Force (Join-Path $game 'Source'), (Join-Path $caseRoot 'Game'), (Join-Path $caseRoot 'Runtime') | Out-Null
try {
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup><ItemGroup><Content Include="extra.txt" CopyToOutputDirectory="Always" /></ItemGroup></Project>' | Set-Content (Join-Path $game 'Source/Fixture.csproj')
    'public class Fixture { public static int Value => 7; }' | Set-Content (Join-Path $game 'Source/Fixture.cs')
    'extra payload' | Set-Content (Join-Path $game 'Source/extra.txt')
    'param($Phase,$GameDirectory,$RuntimeDirectory,$DefinitionPath); Add-Content -LiteralPath ($DefinitionPath + ".phases") -Value $Phase' | Set-Content (Join-Path $game 'Source/Validate.ps1')
    'synthetic code' | Set-Content (Join-Path $caseRoot 'Game/code.dll')
    $definition = @{ appId=123; gameFolder='Fixture'; releaseDate='2026-11-11'; development=$true;
        runtime=@{id='fixture';url='https://example.com/runtime.zip';sha256=('0'*64)};
        targets=@(@{path='code.dll';sha256=(Get-FileHash (Join-Path $caseRoot 'Game/code.dll')).Hash});files=@();features=@();logTemplates=@{} }
    $definition | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $game 'definition.json')
    @{projects=@('Source/Fixture.csproj');validator='Source/Validate.ps1';artifacts=@(
        @{project='Source/Fixture.csproj';file='Fixture.dll';path='BepInEx/plugins/Fixture/Fixture.dll'},
        @{project='Source/Fixture.csproj';file='extra.txt';path='BepInEx/plugins/Fixture/extra.txt'})} | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $game 'build.json')
    & (Join-Path $PSScriptRoot 'BuildGameMod.ps1') -GameFolder Fixture -DefinitionsRoot (Join-Path $caseRoot 'Games') -GameDirectory (Join-Path $caseRoot 'Game') -RuntimeDirectory (Join-Path $caseRoot 'Runtime')
    $built = Get-Content (Join-Path $game 'definition.json') -Raw | ConvertFrom-Json
    if (@($built.files).Count -ne 2) { throw 'Missing payloads' }
    foreach ($file in $built.files) { if ((Get-FileHash (Join-Path $game ('Payload/' + $file.path))).Hash -ne $file.sha256) { throw 'Payload hash mismatch' } }
    if ((Get-Content (Join-Path $game 'definition.json.phases')) -join ',' -ne 'BeforeBuild,AfterBuild') { throw 'Validation phases missing' }
    $outputRoot = Join-Path $caseRoot 'CoreOutput/'
    & dotnet build (Join-Path $root 'Windows/Core/Core.csproj') -c Release "-p:ModDefinitionsRoot=$(Join-Path $caseRoot 'Games')" "-p:BaseOutputPath=$outputRoot" "-p:BaseIntermediateOutputPath=$(Join-Path $caseRoot 'CoreObj/')"
    if ($LASTEXITCODE -ne 0) { throw 'Discovery fixture build failed' }
    $assemblyPath = (Get-ChildItem $outputRoot -Recurse -Filter KairosoftGameToolbox.Core.dll | Select-Object -First 1).FullName
    $assembly = [Reflection.Assembly]::LoadFrom($assemblyPath)
    $type = $assembly.GetType('KairosoftGameToolbox.Services.BundledModService', $true)
    $definitions = $type.GetProperty('Definitions').GetValue($null)
    if ($definitions.Count -ne 1 -or $definitions[0].AppId -ne 123) { throw 'Automatic definition registration failed' }
    $open = $type.GetMethod('OpenPayload', [Reflection.BindingFlags]'Static,NonPublic')
    foreach ($file in $definitions[0].Files) {
        $stream = $open.Invoke($null, @($definitions[0], $file))
        try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) } finally { $stream.Dispose() }
        if ($hash -ne $file.Sha256) { throw 'Embedded payload discovery failed' }
    }
    Write-Output 'PASS: generic build, multiple payloads, validator phases, automatic resource discovery and hashes.'
} finally {
    $resolved = (Resolve-Path -LiteralPath $caseRoot).Path
    $boundary = [IO.Path]::GetFullPath($testsRoot).TrimEnd('\') + '\'
    if (-not $resolved.StartsWith($boundary, [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup outside test directory' }
    # 加载的程序集可能仍被 PowerShell 占用；可重建夹具留在忽略目录中。
}
