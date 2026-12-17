# Publishes the self-contained single-file ScreenTranslate.exe to artifacts/publish.
# Usage: pwsh tools/publish.ps1   (or: powershell -ExecutionPolicy Bypass -File tools/publish.ps1)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\ScreenTranslate.App\ScreenTranslate.App.csproj'
$output = Join-Path $root 'artifacts\publish'

if (Test-Path $output) {
    Remove-Item $output -Recurse -Force
}

dotnet publish $project `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishTrimmed=false `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -p:SatelliteResourceLanguages=en `
    -o $output

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Get-ChildItem $output | ForEach-Object {
    Write-Host ("artifact: {0} ({1:N1} MB)" -f $_.Name, ($_.Length / 1MB))
}
