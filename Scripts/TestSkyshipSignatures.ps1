[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$RuntimeDirectory,
    [Parameter(Mandatory)][string]$PlanPath,
    [string]$PluginDll
)
$ErrorActionPreference = 'Stop'
Add-Type -LiteralPath (Join-Path $RuntimeDirectory 'BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDirectory 'BepInEx/interop/Assembly-CSharp.dll'))
$plugin = $null
try {
    $types = @{}
    function Add-TypeMap($type) {
        $types[$type.FullName.Replace('/', '+')] = $type
        foreach ($nested in $type.NestedTypes) { Add-TypeMap $nested }
    }
    foreach ($type in $assembly.MainModule.Types) { Add-TypeMap $type }
    $planText = Get-Content -LiteralPath $PlanPath -Raw
    $plan = @($planText | ConvertFrom-Json)
    $seen = @{}
    foreach ($hook in $plan) {
        $type = $types[$hook.type]
        if ($null -eq $type) { throw "Missing type: $($hook.type)" }
        $methods = @($type.Methods | Where-Object {
            $_.Name -ceq $hook.method -and
            (($_.Parameters | ForEach-Object { $_.ParameterType.FullName.Replace('/', '+') }) -join ',') -ceq ($hook.parameters -join ',')
        })
        if ($methods.Count -ne 1 -or ($methods[0].IsStatic -ne [bool]$hook.static) -or $methods[0].ReturnType.FullName.Replace('/', '+') -cne $hook.returns) {
            throw "Control signature mismatch: $($hook.type).$($hook.method)"
        }
        $key = $methods[0].FullName
        if ($seen.ContainsKey($key)) { throw "Duplicate hook: $key" }; $seen[$key] = $true
        if ($hook.kind -notin @('point','inventory','lifecycle','access')) { throw 'Unknown control kind' }
        if ($hook.reader) {
            $reader = @()
            $search = $type
            while ($null -ne $search -and $reader.Count -eq 0) {
                $reader = @($search.Methods | Where-Object { $_.Name -ceq $hook.reader -and -not $_.IsStatic -and
                    $_.ReturnType.FullName -in @('System.Int32','System.Int64') -and
                    (($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join ',') -ceq $(if ($hook.indexed) {'System.Int32'} else {''}) })
                $search = if ($search.BaseType) { $types[$search.BaseType.FullName.Replace('/', '+')] } else { $null }
            }
            if ($reader.Count -ne 1) { throw "Reader mismatch: $($hook.type).$($hook.reader)" }
        } elseif ($hook.kind -notin @('lifecycle','access')) { throw 'Resource control requires a reader' }
    }
    # The indexed point cap is an encrypted long. Verify its public numeric accessor without running the game.
    $library = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDirectory 'BepInEx/interop/KairoLibrary.dll'))
    try {
        $secure = @($library.MainModule.Types | Where-Object FullName -ceq 'kairo.unity.secure.XLong')
        if ($secure.Count -ne 1) { throw 'Missing XLong cap type' }
        $getter = @($secure[0].Methods | Where-Object { $_.Name -ceq 'get_Value' -and -not $_.IsStatic -and $_.Parameters.Count -eq 0 -and $_.ReturnType.FullName -ceq 'System.Int64' })
        if ($getter.Count -ne 1) { throw 'Missing numeric XLong.Value cap reader' }
    } finally { $library.Dispose() }
    if ($PluginDll) {
        $plugin = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $PluginDll).Path)
        $resource = @($plugin.MainModule.Resources | Where-Object Name -eq 'ControlPlan.json')
        if ($resource.Count -ne 1) { throw 'Embedded control plan missing' }
        $reader = [IO.StreamReader]::new($resource[0].GetResourceStream())
        try { if ($reader.ReadToEnd().TrimStart([char]0xFEFF).Trim() -cne $planText.TrimStart([char]0xFEFF).Trim()) { throw 'Embedded control plan differs' } }
        finally { $reader.Dispose() }
    }
    Write-Host "PASS: $($plan.Count) control signatures, numeric readers and embedded plan; runtime hooks still require gameplay."
} finally { if ($plugin) { $plugin.Dispose() }; $assembly.Dispose() }
