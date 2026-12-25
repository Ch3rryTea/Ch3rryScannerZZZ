<#
.SYNOPSIS
    Safely initializes Git and verifies the Ch3rryScanner .NET 8 bootstrap inside the Ch3rryScanner folder.
.DESCRIPTION
    Run from inside Desktop\Ch3rryScanner after extracting Ch3rryScanner-bootstrap.zip.
    Stops immediately on any non-zero native command exit code. Does not touch LegacyCode/ or any files outside Ch3rryScanner.
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)]
        [string]$FilePath,
        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]]$Arguments
    )

    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed with exit code $LASTEXITCODE`: $FilePath $($Arguments -join ' ')"
    }
}

$currentDirName = Split-Path -Leaf (Get-Location)
if ($currentDirName -ne "Ch3rryScanner") {
    throw "Please run bootstrap.ps1 from inside the 'Ch3rryScanner' directory (current: '$currentDirName')."
}

Write-Host "Checking required tools..." -ForegroundColor Cyan
Invoke-Native git --version
$dotnetVersion = (& dotnet --version)
if ($LASTEXITCODE -ne 0) {
    throw "dotnet SDK not found or failed (exit code $LASTEXITCODE)."
}
Write-Host "dotnet SDK: $dotnetVersion"
if (-not $dotnetVersion.StartsWith("8.")) {
    Write-Warning "Expected .NET 8 SDK (found $dotnetVersion). Proceeding, but verify net8.0 targeting pack is installed."
}

if (-not (Test-Path ".git")) {
    Write-Host "Initializing Git repository on branch 'main'..." -ForegroundColor Cyan
    Invoke-Native git init -b main
} else {
    Write-Host "Git repository already initialized." -ForegroundColor Yellow
}

if (Test-Path "LegacyCode") {
    $ignored = (& git check-ignore LegacyCode 2>$null)
    if ($LASTEXITCODE -ne 0 -or -not $ignored) {
        throw "Safety check failed: LegacyCode/ is not ignored by .gitignore. Aborting before staging."
    }
    Write-Host "Verified LegacyCode/ is ignored by .gitignore." -ForegroundColor Green
}

Write-Host "Running restore, format check, build, and tests..." -ForegroundColor Cyan
Invoke-Native dotnet restore Ch3rryScanner.sln
Invoke-Native dotnet format Ch3rryScanner.sln --verify-no-changes
Invoke-Native dotnet build Ch3rryScanner.sln -c Release -warnaserror --no-restore
Invoke-Native dotnet test Ch3rryScanner.sln -c Release --no-build --verbosity normal

Write-Host "Staging bootstrap files (excluding LegacyCode/)..." -ForegroundColor Cyan
Invoke-Native git add GEMINI.md .gitignore .editorconfig Directory.Build.props MIGRATION_NOTES.md Ch3rryScanner.sln bootstrap.ps1 .github/ src/ tests/

Invoke-Native git status --short

& git rev-parse --verify HEAD 2>$null | Out-Null
$hasCommits = ($LASTEXITCODE -eq 0)

if (-not $hasCommits) {
    $gitName = (& git config user.name 2>$null)
    $gitEmail = (& git config user.email 2>$null)
    if (-not $gitName -or -not $gitEmail) {
        throw "Git user.name and/or user.email are not configured. Run 'git config user.name "Your Name"' and 'git config user.email "you@example.com"', then re-run bootstrap.ps1."
    }
    Invoke-Native git commit -m "chore: bootstrap Ch3rryScanner repo and Slice 1 project layout"
} else {
    Write-Host "HEAD already exists; skipping automatic initial commit. Review 'git status' and commit manually if needed." -ForegroundColor Yellow
}

$sliceBranch = "feat/core-disc-domain-zod"
$branchExists = (& git branch --list $sliceBranch)
if ($LASTEXITCODE -ne 0) {
    throw "Failed to query git branches."
}

if (-not $branchExists) {
    Invoke-Native git checkout -b $sliceBranch
    Write-Host "Switched to new Slice 1 branch: $sliceBranch" -ForegroundColor Green
} else {
    Write-Host "Branch '$sliceBranch' already exists." -ForegroundColor Yellow
}

Write-Host "Bootstrap complete!" -ForegroundColor Green
