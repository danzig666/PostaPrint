<#
.SYNOPSIS
  PostaPrint build: fordítás, tesztek, önálló (self-contained) kiadás, hordozható ZIP és telepítő.
.DESCRIPTION
  A .NET 10 SDK-t a PATH-ban, a %USERPROFILE%\.dotnet mappában vagy a Program Files alatt keresi.
  Kimenet: artifacts\ (PostaPrint-<verzió>-portable-win-x64.zip, PostaPrint-<verzió>-Setup.exe).
.PARAMETER SkipTests
  A tesztek kihagyása.
.PARAMETER Configuration
  Release (alapértelmezés) vagy Debug.
#>
param(
    [switch]$SkipTests,
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

function Find-Dotnet {
    $candidates = @()
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { $candidates += $cmd.Source }
    $candidates += (Join-Path $env:USERPROFILE ".dotnet\dotnet.exe")
    $candidates += (Join-Path $env:ProgramFiles "dotnet\dotnet.exe")
    foreach ($c in $candidates) {
        if ($c -and (Test-Path $c)) {
            $sdks = & $c --list-sdks 2>$null
            if ($sdks -match "^10\.") { return $c }
        }
    }
    throw "Nem található .NET 10 SDK. Telepítse: https://dotnet.microsoft.com/download/dotnet/10.0"
}

$dotnet = Find-Dotnet
$env:DOTNET_ROOT = Split-Path $dotnet
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
Write-Host "dotnet: $dotnet"

[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { $version = "1.0.0" }
$artifacts = Join-Path $root "artifacts"
$publish = Join-Path $artifacts "publish\PostaPrint"
if (Test-Path $artifacts) { Remove-Item $artifacts -Recurse -Force }
New-Item -ItemType Directory -Force $publish | Out-Null

Write-Host "== Fordítás ($Configuration) =="
& $dotnet build (Join-Path $root "PostaPrint.sln") -c $Configuration --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "A fordítás sikertelen." }

if (-not $SkipTests) {
    Write-Host "== Tesztek =="
    & $dotnet test (Join-Path $root "tests\PostaPrint.Tests\PostaPrint.Tests.csproj") -c $Configuration --no-build --nologo
    if ($LASTEXITCODE -ne 0) { throw "A tesztek hibával zárultak." }
}

Write-Host "== Kiadás (önálló, $Runtime) =="
& $dotnet publish (Join-Path $root "src\PostaPrint.App\PostaPrint.App.csproj") -c $Configuration -r $Runtime --self-contained true `
    -p:PublishReadyToRun=false -p:DebugType=none -o $publish --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "A kiadás sikertelen." }

Write-Host "== Hordozható ZIP =="
$portableDir = Join-Path $artifacts "portable\PostaPrint"
New-Item -ItemType Directory -Force $portableDir | Out-Null
Copy-Item (Join-Path $publish "*") $portableDir -Recurse -Force
'{ "DataDirectory": "Adatok" }' | Out-File -Encoding utf8 (Join-Path $portableDir "portable.json")
$portableZip = Join-Path $artifacts "PostaPrint-$version-portable-$Runtime.zip"
Compress-Archive -Path $portableDir -DestinationPath $portableZip -CompressionLevel Optimal

Write-Host "== Telepítő =="
$payloadDir = Join-Path $root "src\PostaPrint.Setup\payload"
New-Item -ItemType Directory -Force $payloadDir | Out-Null
$payload = Join-Path $payloadDir "PostaPrint-payload.zip"
if (Test-Path $payload) { Remove-Item $payload -Force }
Compress-Archive -Path (Join-Path $publish "*") -DestinationPath $payload -CompressionLevel Optimal
$setupOut = Join-Path $artifacts "setup"
& $dotnet publish (Join-Path $root "src\PostaPrint.Setup\PostaPrint.Setup.csproj") -c $Configuration -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none `
    -o $setupOut --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "A telepítő fordítása sikertelen." }
Copy-Item (Join-Path $setupOut "PostaPrint-Setup.exe") (Join-Path $artifacts "PostaPrint-$version-Setup.exe")
Remove-Item $payload -Force
# Köztes mappák törlése: csak a ZIP és a telepítő marad.
foreach ($d in @("publish", "portable", "setup")) { Remove-Item (Join-Path $artifacts $d) -Recurse -Force -ErrorAction SilentlyContinue }

Write-Host ""
Write-Host "Kész:"
Get-ChildItem $artifacts -File | ForEach-Object { "  {0}  ({1:N1} MB)" -f $_.Name, ($_.Length / 1MB) }
