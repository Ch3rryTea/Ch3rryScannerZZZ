param(
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $repoRoot
try {
    # Close any running instance to avoid file locks during build/packaging
    Get-Process -Name 'Ch3rryScanner' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

    # Read Version from Directory.Build.props
    [xml]$props = Get-Content (Join-Path $repoRoot 'Directory.Build.props') -Raw
    $version = ($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($version)) {
        $version = '1.0.0'
    }

    Write-Host "=== Packaging Ch3rryScanner v$version ===" -ForegroundColor Cyan

    Write-Host '[1/4] Checking formatting...'
    dotnet format Ch3rryScanner.sln --verify-no-changes
    if ($LASTEXITCODE -ne 0) { throw "dotnet format failed with exit code $LASTEXITCODE." }

    Write-Host '[2/4] Building Release (-warnaserror)...'
    dotnet build Ch3rryScanner.sln -c Release -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE." }

    if (-not $SkipTests) {
        Write-Host '[3/4] Running tests...'
        dotnet test Ch3rryScanner.sln -c Release --verbosity normal --blame-hang-timeout 10s
        if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE." }
    }
    else {
        Write-Host '[3/4] Skipping tests (-SkipTests).' -ForegroundColor Yellow
    }

    Write-Host '[4/4] Assembling portable release zip...'
    $buildOutput = Join-Path $repoRoot 'src\ZzzScanner.App\bin\Release\net8.0-windows'
    if (-not (Test-Path (Join-Path $buildOutput 'Ch3rryScanner.exe'))) {
        throw "Build output not found at '$buildOutput'."
    }

    $releaseRoot = Join-Path $repoRoot 'release'
    $packageName = "Ch3rryScanner-v$version-win-x64"
    $stageDir = Join-Path $releaseRoot $packageName
    $zipPath = Join-Path $releaseRoot "$packageName.zip"

    if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
    if (Test-Path $zipPath) { Remove-Item -Force $zipPath }

    $appDest = Join-Path $stageDir 'net8.0-windows'
    New-Item -ItemType Directory -Path $appDest -Force | Out-Null

    # Copy build output while excluding runtime/user scratch artifacts
    Copy-Item -Path (Join-Path $buildOutput '*') -Destination $appDest -Recurse -Force
    $excludePatterns = @('Scan_Results', 'DebugImages', 'CapturedImages', 'ScannerOutput', 'settings.json', '*.log', '*.pdb')
    foreach ($pattern in $excludePatterns) {
        Get-ChildItem -Path $appDest -Filter $pattern -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
    }

    # Copy root launcher and release documentation
    $rootFiles = @('Run Ch3rryScanner.bat', 'README.md', 'THIRD_PARTY_NOTICES.txt', 'LICENSE')
    foreach ($file in $rootFiles) {
        $srcFile = Join-Path $repoRoot $file
        if (Test-Path $srcFile) {
            Copy-Item -Path $srcFile -Destination (Join-Path $stageDir $file) -Force
        }
        elseif ($file -eq 'LICENSE') {
            Write-Warning "LICENSE file not found at repository root. Add Apache-2.0 LICENSE before publishing."
        }
        else {
            throw "Required release file missing: '$file'."
        }
    }

    Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -Force
    Write-Host "Release archive created: $zipPath" -ForegroundColor Green
}
finally {
    Pop-Location
}
