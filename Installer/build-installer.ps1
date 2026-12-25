param(
    [string]$Runtime = "win-x64",
    [string]$Configuration = "Release",
    [switch]$FrameworkDependent
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $repoRoot "MySqlQueryBrowser\MySqlQueryBrowser.csproj"
$installerProj = Join-Path $repoRoot "SQLSpark.Installer\SQLSpark.Installer.csproj"
$stageDir = Join-Path $PSScriptRoot "Stage"
$payloadZip = Join-Path $repoRoot "SQLSpark.Installer\payload.zip"
$outputDir = Join-Path $PSScriptRoot "Output"

$selfContained = if ($FrameworkDependent) { "false" } else { "true" }

Write-Host "1/3 Publishing SQLSpark ($Configuration, $Runtime, self-contained=$selfContained)..." -ForegroundColor Cyan
if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
dotnet publish $appProj -c $Configuration -r $Runtime --self-contained $selfContained -o $stageDir
if ($LASTEXITCODE -ne 0) { throw "Failed to publish SQLSpark." }

Write-Host "2/3 Packaging payload.zip..." -ForegroundColor Cyan
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "3/3 Building single-file SQLSpark-Setup.exe..." -ForegroundColor Cyan
if (Test-Path $outputDir) { Remove-Item $outputDir -Recurse -Force }
dotnet publish $installerProj -c $Configuration -r $Runtime --self-contained $selfContained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $outputDir
if ($LASTEXITCODE -ne 0) { throw "Failed to publish SQLSpark-Setup.exe." }

Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue
$setupExe = Join-Path $outputDir "SQLSpark-Setup.exe"
$sizeMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 1)
Write-Host ""
Write-Host "DONE! Installer ready: $setupExe ($sizeMb MB)" -ForegroundColor Green
