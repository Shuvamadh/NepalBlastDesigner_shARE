# Builds the beta package: self-contained app + bundled Gmsh (tools\gmsh, with its source in tools\sources),
# as a zip and as a Windows installer. OpenCourant is left out unless -IncludeOpenCourant (see THIRD_PARTY_NOTICES.md).
#   pwsh packaging/build_installer.ps1 -Name TUNDRA-beta-13 [-BuildId share-13] [-Iscc <path to ISCC.exe>]
param(
    [switch]$IncludeOpenCourant,
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$BuildId = 'local',
    [string]$Iscc = '',
    [string]$OutRoot = 'out'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    $folder = Join-Path $OutRoot "$Name-win-x64"
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
    if ($IncludeOpenCourant) { & (Join-Path $repo 'scripts\fetch_sim_tools.ps1') } else { & (Join-Path $repo 'scripts\fetch_sim_tools.ps1') -GmshOnly }
    dotnet publish src/NepalBlastDesigner.UI -c Release -r win-x64 --self-contained true `
        -p:IncludeSmokes=false -p:DebugType=none -p:DebugSymbols=false -p:BuildId=$BuildId `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $folder
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
    if (-not (Test-Path (Join-Path $folder 'tools\gmsh\gmsh.exe'))) { throw "Gmsh was not bundled" }
    if (-not $IncludeOpenCourant -and (Test-Path (Join-Path $folder 'tools\opencourant'))) { throw "OpenCourant must not be in this build" }

    $zip = Join-Path $OutRoot "$Name-win-x64.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path $folder -DestinationPath $zip

    if (-not $Iscc) {
        $Iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
            Where-Object { Test-Path $_ } | Select-Object -First 1
    }
    if (-not $Iscc) { throw "Inno Setup 6 (ISCC.exe) not found" }
    $version = (Select-Xml -Path Directory.Build.props -XPath '//Version').Node.InnerText
    & $Iscc "/DAppFolder=$((Resolve-Path $folder).Path)" "/DAppVersion=$version ($BuildId)" "/DOutputName=$Name-setup" `
        "/O$((Resolve-Path $OutRoot).Path)" (Join-Path $PSScriptRoot 'TUNDRA.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
    "ZIP=$zip"
    "SETUP=$(Join-Path $OutRoot "$Name-setup.exe")"
}
finally { Pop-Location }
