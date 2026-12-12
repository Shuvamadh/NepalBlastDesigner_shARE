<#
.SYNOPSIS
    Fetch the simulation tools (OpenCourant + Gmsh, unmodified) into third_party/sim-tools/ (gitignored)
    so `dotnet publish -r win-x64` bundles them. Run on the Windows build PC before publishing.

.DESCRIPTION
    Downloads, verifies SHA-256 and extracts only what the solver needs. Pins live in scripts/sim-tools.lock
    (and the OpenCourant release zip hash below). A missing pin is recorded on first use (trust on first
    use); commit scripts/sim-tools.lock afterwards. Later runs fail on any mismatch.
    Optional env overrides pointing to local files: SIMTOOLS_OC_ZIP, SIMTOOLS_OC_SRC, SIMTOOLS_GMSH_ZIP,
    SIMTOOLS_GMSH_SRC, SIMTOOLS_DEST. Equivalent of scripts/fetch_sim_tools.sh.
    -GmshOnly fetches Gmsh and its source only. The public beta uses it: OpenCourant's Windows package carries
    Siemens' closed hm_reader library, whose licence grants use only, so the app downloads OpenCourant on request
    (Install OpenCourant in the simulation Tools tab) instead of shipping it.
#>
param([switch]$GmshOnly)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Root = Split-Path -Parent $PSScriptRoot
$Dest = if ($env:SIMTOOLS_DEST) { $env:SIMTOOLS_DEST } else { Join-Path $Root 'third_party\sim-tools' }
$Lock = Join-Path $PSScriptRoot 'sim-tools.lock'

$OcCommit  = 'cb760c206e346eff12161a2268b134ef9d48a4ef'
$Pins = @{
    opencourant_win64_zip  = '6d0ea8b43b68aa12f0a2787b339384a554978cbb65a5d3dbaf1e40598f02e7e6'
    opencourant_source_zip = ''
    gmsh_win64_zip         = 'a8208b56aedee3434907a893e303422acacd9003140766e09f2abbc664ba7157'
    gmsh_source_tgz        = 'be3f66f225d27ba9fa014f07e83169285da8a051b0e8ab7103d88066b39bdd3e'
}

function Get-Lock([string]$key) {
    if (-not (Test-Path $Lock)) { return '' }
    foreach ($l in Get-Content $Lock) {
        if ($l -match '^\s*#' -or [string]::IsNullOrWhiteSpace($l)) { continue }
        $p = $l -split '\s+'
        if ($p[0] -eq $key -and $p.Count -ge 2) { return $p[1] }
    }
    return ''
}
function Set-Lock([string]$key, [string]$hash) {
    $lines = @(); if (Test-Path $Lock) { $lines = @(Get-Content $Lock | Where-Object { $_ -notmatch "^$key\s" }) }
    $lines += "$key $hash"
    Set-Content -Path $Lock -Value $lines -Encoding ascii
}

# Returns the path of the verified file (the override, a cached download or a fresh download).
function Get-Verified([string]$key, [string]$url, [string]$override, [string]$out) {
    $expected = $Pins[$key]; if (-not $expected) { $expected = Get-Lock $key }
    $isOverride = [bool]$override
    if ($isOverride) {
        if (-not (Test-Path $override)) { throw "Override file $override not found" }
        $out = $override
    } elseif (-not (Test-Path $out)) {
        Write-Host "Downloading $url"
        New-Item -ItemType Directory -Force -Path (Split-Path $out) | Out-Null
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $url -OutFile "$out.part" -UseBasicParsing
        Move-Item "$out.part" $out -Force
    }
    $actual = (Get-FileHash -Algorithm SHA256 -Path $out).Hash.ToLowerInvariant()
    if (-not $expected) {
        Set-Lock $key $actual
        Write-Host "NOTE: no pinned hash for $key; trust on first use: recorded $actual in scripts/sim-tools.lock."
        Write-Host "      Commit scripts/sim-tools.lock so later runs verify this download."
    } elseif ($expected.ToLowerInvariant() -ne $actual) {
        if (-not $isOverride) { Remove-Item $out -Force }
        throw "SHA-256 mismatch for $key ($out): expected $expected, actual $actual"
    } else {
        Write-Host "OK $key sha256 $actual"
    }
    return $out
}

function Expand-Entries([string]$zip, [scriptblock]$select, [scriptblock]$target) {
    $za = [System.IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($e in $za.Entries) {
            if ($e.FullName.EndsWith('/')) { continue }
            if (-not (& $select $e.FullName)) { continue }
            $t = & $target $e.FullName
            New-Item -ItemType Directory -Force -Path (Split-Path $t) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, $t, $true)
        }
    } finally { $za.Dispose() }
}

New-Item -ItemType Directory -Force -Path (Join-Path $Dest 'sources'), (Join-Path $Dest 'cache') | Out-Null

# ---- OpenCourant (solver) ---------------------------------------------------------------------
$ocDir = Join-Path $Dest 'opencourant'
if ($GmshOnly) {
    if (Test-Path $ocDir) { Remove-Item $ocDir -Recurse -Force }
    Get-ChildItem (Join-Path $Dest 'sources') -Filter 'opencourant-*' -ErrorAction SilentlyContinue | Remove-Item -Force
} else {
$ocZip = Get-Verified 'opencourant_win64_zip' 'https://github.com/OpenCourant/opencourant/releases/download/latest-20261011/OpenCourant_win64.zip' $env:SIMTOOLS_OC_ZIP (Join-Path $Dest 'cache\OpenCourant_win64.zip')
if (Test-Path $ocDir) { Remove-Item $ocDir -Recurse -Force }
$ocSelect = {
    param($n)
    $n -in @('OpenCourant/exec/starter_win64.exe', 'OpenCourant/exec/engine_win64.exe', 'OpenCourant/exec/anim_to_vtk_win64.exe', 'OpenCourant/COPYRIGHT.md') -or
    $n -like 'OpenCourant/hm_cfg_files/*' -or $n -like 'OpenCourant/licenses/*' -or
    $n -like 'OpenCourant/extlib/intelOneAPI_runtime/license/*' -or
    ($n -match '^OpenCourant/extlib/(hm_reader/win64|h3d/lib/win64|intelOneAPI_runtime/win64)/[^/]+\.dll$')
}
Expand-Entries $ocZip $ocSelect { param($n) Join-Path $ocDir ($n.Substring('OpenCourant/'.Length)) }
foreach ($f in 'exec\starter_win64.exe', 'exec\engine_win64.exe', 'exec\anim_to_vtk_win64.exe') {
    if (-not (Test-Path (Join-Path $ocDir $f))) { throw "$f missing after extraction" }
}

# ---- OpenCourant source (AGPL corresponding source) -------------------------------------------
$ocSrcOut = Join-Path $Dest "sources\opencourant-$OcCommit-source.zip"
$p = Get-Verified 'opencourant_source_zip' "https://github.com/OpenCourant/opencourant/archive/$OcCommit.zip" $env:SIMTOOLS_OC_SRC $ocSrcOut
if ($p -ne $ocSrcOut) { Copy-Item $p $ocSrcOut -Force }
}

# ---- Gmsh -------------------------------------------------------------------------------------
$gZip = Get-Verified 'gmsh_win64_zip' 'https://gmsh.info/bin/Windows/gmsh-4.15.2-Windows64.zip' $env:SIMTOOLS_GMSH_ZIP (Join-Path $Dest 'cache\gmsh-4.15.2-Windows64.zip')
$gDir = Join-Path $Dest 'gmsh'
if (Test-Path $gDir) { Remove-Item $gDir -Recurse -Force }
# Top-level files of the package folder only (gmsh.exe, licence, credits, any DLL next to the exe).
Expand-Entries $gZip { param($n) ($n -split '/').Count -eq 2 } { param($n) Join-Path $gDir (($n -split '/')[1]) }
if (-not (Test-Path (Join-Path $gDir 'gmsh.exe'))) { throw 'gmsh.exe missing after extraction' }

$gSrcOut = Join-Path $Dest 'sources\gmsh-4.15.2-source.tgz'
$p = Get-Verified 'gmsh_source_tgz' 'https://gmsh.info/src/gmsh-4.15.2-source.tgz' $env:SIMTOOLS_GMSH_SRC $gSrcOut
if ($p -ne $gSrcOut) { Copy-Item $p $gSrcOut -Force }

Write-Host "Done. Tools are in $Dest ($(if ($GmshOnly) { 'gmsh, sources' } else { 'opencourant, gmsh, sources' }))."
Write-Host 'Next: dotnet publish src\NepalBlastDesigner.UI -c Release -r win-x64 -o dist\NepalBlastDesigner_vNNN'
