param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $projectDir "dist"

if (Test-Path $outDir) {
    Remove-Item $outDir -Recurse -Force
}

$scFlag = if ($SelfContained) { "true" } else { "false" }

Write-Host "Building QuadDir (SelfContained=$scFlag)..." -ForegroundColor Cyan

dotnet publish "$projectDir\QuadDir.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained $scFlag `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $outDir

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "`nBuild succeeded! Output: $outDir\QuadDir.exe" -ForegroundColor Green
Get-Item "$outDir\QuadDir.exe" | Select-Object Name, Length, LastWriteTime
