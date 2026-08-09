param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

# Produces a self-contained single-file SideFlow.exe plus a zip package for sharing.

$projectPath = Join-Path $PSScriptRoot "src\Tasklist.App\Tasklist.App.csproj"
$outputDirectory = Join-Path $PSScriptRoot "publish\SideFlow-$Runtime"
$zipPath = Join-Path $PSScriptRoot "publish\SideFlow-$Runtime.zip"

if (Test-Path $outputDirectory) {
    Remove-Item -LiteralPath $outputDirectory -Recurse -Force
}

if (Test-Path $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

dotnet publish $projectPath `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -o $outputDirectory `
    /p:PublishSingleFile=true `
    /p:IncludeNativeLibrariesForSelfExtract=true `
    /p:DebugType=None `
    /p:DebugSymbols=false

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

Compress-Archive -Path (Join-Path $outputDirectory "*") -DestinationPath $zipPath

Write-Host ""
Write-Host "Built executable:" (Join-Path $outputDirectory "SideFlow.exe")
Write-Host "Built zip package:" $zipPath
