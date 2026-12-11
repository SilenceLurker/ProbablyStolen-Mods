[CmdletBinding()]
param(
    [string]$GameRoot = (Join-Path $PSScriptRoot '..'),
    [string[]]$ModFolders
)

$ErrorActionPreference = 'Stop'
$GameRoot = (Resolve-Path -LiteralPath $GameRoot).Path
if (-not $ModFolders) {
    $ModFolders = @('ContentRegistry/packages/ProbablyRegistry', 'BetterChemistry/packages/BetterChemistry',
        'ProbablyMCP/packages/ProbablyMCP', 'ContentRegistry/packages/RegistryExample') |
        ForEach-Object { Join-Path (Join-Path $PSScriptRoot '..') $_ }
}
$managed = Join-Path $GameRoot 'Probably Stolen_Data/Managed'
foreach ($name in @('UnityEngine.CoreModule.dll', 'Newtonsoft.Json.dll', 'DseCecil.dll', 'Assembly-CSharp.dll')) {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $managed $name))
}
$gameAssemblies = @(Get-ChildItem -LiteralPath $managed -Filter '*.dll' | ForEach-Object BaseName)
$retiring = @('reflection-external', 'native', 'dynamic-code', 'threads')
$known = @{}
foreach ($folder in @($ModFolders) + @(Get-ChildItem -LiteralPath (Join-Path $GameRoot 'Mods') -Directory | ForEach-Object FullName)) {
    $file = Join-Path $folder 'manifest.xml'
    if (Test-Path -LiteralPath $file) {
        [xml]$manifest = Get-Content -LiteralPath $file -Raw
        if (-not $known.ContainsKey([string]$manifest.Manifest.ID)) { $known[[string]$manifest.Manifest.ID] = $manifest }
    }
}
foreach ($folder in $ModFolders) {
    $folder = (Resolve-Path -LiteralPath $folder).Path
    [xml]$manifest = Get-Content -LiteralPath (Join-Path $folder 'manifest.xml') -Raw
    $id = [string]$manifest.Manifest.ID
    if ($null -eq $manifest.Manifest.SelectSingleNode('Capabilities')) { throw "$id is missing Capabilities." }
    $capabilities = @($manifest.Manifest.Capabilities.Capability | Where-Object { $_ })
    if ($capabilities | Where-Object { $_ -in $retiring }) { throw "$id declares a retired capability." }
    $assemblies = @($manifest.Manifest.Assemblies.Assembly | ForEach-Object { [string]$_ })
    if (-not $assemblies.Count) { throw "$id has no listed assemblies." }
    $listed = @($assemblies | ForEach-Object { (Resolve-Path -LiteralPath (Join-Path $folder $_)).Path })
    foreach ($dll in $listed) {
        if (-not $dll.StartsWith($folder + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "$id lists an assembly outside its own release folder."
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $folder -Recurse -File) {
        if ($file.Extension -eq '.dll') {
            if ($file.FullName -notin $listed) { throw "$id carries an unlisted DLL: $($file.Name)" }
            if ($file.BaseName -in $gameAssemblies) { throw "$id bundles a game/framework DLL: $($file.Name)" }
        }
        elseif ($file.Name -notin @('LICENSE', 'NOTICE') -and $file.Extension -notin @('.xml', '.json', '.txt', '.md', '.png', '.jpg', '.jpeg', '.ogg', '.wav', '.mp3', '.csv', '.ttf', '.otf', '.pdb')) {
            throw "$id carries a file outside these projects' release allowlist: $($file.Name). Keep scripts and build files outside the Mod folder."
        }
    }
    $allowed = @($gameAssemblies) + @($assemblies | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) })
    foreach ($dependency in @($manifest.Manifest.Prerequisites.Mod | Where-Object { $_ })) {
        if (-not $known.ContainsKey([string]$dependency)) { throw "$id has an unavailable prerequisite: $dependency" }
        $allowed += @($known[[string]$dependency].Manifest.Assemblies.Assembly | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension([string]$_) })
    }
    $scan = [ModScanner]::Scan([string[]]$listed, [string[]]$allowed, $folder, $true)
    $undeclared = @($scan.Capabilities | Where-Object { $_ -notin $capabilities })
    if ($scan.Error -or $scan.Refused -or $scan.UsesDeprecatedCapability -or $scan.Pending.Count -gt 0 -or $undeclared.Count -gt 0) {
        throw "$id failed compatibility checks: $($scan.Error) $($scan.FormatFindings(100))"
    }
    [pscustomobject]@{
        Mod = $id; Version = [string]$manifest.Manifest.ModVersion
        Game = [PlayerStore]::VERSION_NUMBER; Scanner = [ModScanner]::VERSION
        Methods = $scan.MethodsScanned; Findings = $scan.Findings.Count; Pending = $scan.Pending.Count
        DeclaredCapabilities = $capabilities -join ','
        Result = 'PASS (installed scanner only; rerun after updating game)'
    }
}
