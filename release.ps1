# FocusGuard Release Script
# Usage: .\release.ps1 -Version "1.0.3"
# This script builds, packages, and updates FocusGuard-Latest

param(
    [Parameter(Mandatory=$true)]
    [string]$Version
)

$ErrorActionPreference = "Stop"

$ProjectPath = "src/FocusGuard/FocusGuard.csproj"
$ReleaseDir = "release"
$VersionedDir = "$ReleaseDir/FocusGuard-$Version"
$LatestDir = "$ReleaseDir/FocusGuard-Latest"
$ZipFile = "$ReleaseDir/FocusGuard-$Version.zip"

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "FocusGuard Release Script v$Version" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan

# Step 1: Build the project
Write-Host "`n[1/4] Building FocusGuard..." -ForegroundColor Yellow
dotnet publish $ProjectPath -c Release -r win-x64 --self-contained false -o $VersionedDir --force

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed!" -ForegroundColor Red
    exit 1
}
Write-Host "Build completed successfully." -ForegroundColor Green

# Step 2: Create ZIP package
Write-Host "`n[2/4] Creating ZIP package..." -ForegroundColor Yellow
if (Test-Path $ZipFile) {
    Remove-Item $ZipFile -Force
}
Compress-Archive -Path "$VersionedDir/*" -DestinationPath $ZipFile
Write-Host "Created: $ZipFile" -ForegroundColor Green

# Step 3: Update FocusGuard-Latest
Write-Host "`n[3/4] Updating FocusGuard-Latest..." -ForegroundColor Yellow
if (Test-Path $LatestDir) {
    Remove-Item -Recurse -Force $LatestDir
}
Copy-Item -Recurse $VersionedDir $LatestDir
Write-Host "Updated: $LatestDir" -ForegroundColor Green

# Step 4: Summary
Write-Host "`n[4/4] Release Summary:" -ForegroundColor Yellow
Write-Host "  - Version: $Version" -ForegroundColor White
Write-Host "  - Build: $VersionedDir" -ForegroundColor White
Write-Host "  - Package: $ZipFile" -ForegroundColor White
Write-Host "  - Latest: $LatestDir" -ForegroundColor White

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host "Release $Version ready!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Cyan

Write-Host "`nNext steps:" -ForegroundColor Yellow
Write-Host "  1. Test the build: .\$LatestDir\FocusGuard.exe" -ForegroundColor White
Write-Host "  2. Create GitHub release:" -ForegroundColor White
Write-Host "     gh release create v$Version ./$ZipFile --title `"FocusGuard v$Version`" --notes `"Release notes here`"" -ForegroundColor Gray
