[CmdletBinding()]
param(
    [string]$Version = "0.1.0",
    [string]$FastChessExe = "",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$testsProj = Join-Path $repoRoot "tests\FastChessGui.Tests\FastChessGui.Tests.csproj"
$appProj = Join-Path $repoRoot "src\FastChessGui\FastChessGui.csproj"
$distRoot = Join-Path $repoRoot "dist"
$stageDir = Join-Path $distRoot "FastChessGui-win-x64"
$zipName = "FastChessGui-win-x64-v$Version.zip"
$zipPath = Join-Path $distRoot $zipName
$sumsPath = Join-Path $distRoot "SHA256SUMS.txt"

if ([string]::IsNullOrWhiteSpace($FastChessExe)) {
    $candidates = @(
        $env:FASTCHESS_PATH,
        (Join-Path (Split-Path -Parent $repoRoot) "fastchess\build-win\fastchess.exe"),
        (Join-Path (Split-Path -Parent $repoRoot) "fastchess\fastchess.exe")
    ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

    foreach ($c in $candidates) {
        if (Test-Path $c) {
            $FastChessExe = (Resolve-Path $c).Path
            break
        }
    }
}

if ([string]::IsNullOrWhiteSpace($FastChessExe) -or -not (Test-Path $FastChessExe)) {
    throw "fastchess.exe not found. Pass -FastChessExe <path> or build the sibling fastchess fork first."
}

Write-Host "==> Packaging FastChess GUI v$Version" -ForegroundColor Cyan
Write-Host "    Repo:      $repoRoot"
Write-Host "    fastchess: $FastChessExe"

if (-not $SkipTests) {
    Write-Host "==> Running unit tests (Release)..." -ForegroundColor Cyan
    dotnet test $testsProj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE" }
}

if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

Write-Host "==> Publishing self-contained Windows x64 Release build..." -ForegroundColor Cyan
dotnet publish $appProj `
    -c Release `
    -f net10.0-windows10.0.19041.0 `
    -r win-x64 `
    --self-contained true `
    -p:WindowsOnly=true `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -p:ApplicationDisplayVersion=$Version `
    -o $stageDir `
    --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Write-Host "==> Bundling fastchess.exe and documentation..." -ForegroundColor Cyan
Copy-Item -Path $FastChessExe -Destination (Join-Path $stageDir "fastchess.exe") -Force
Copy-Item -Path (Join-Path $repoRoot "README.md") -Destination (Join-Path $stageDir "README.md") -Force
Copy-Item -Path (Join-Path $repoRoot "pieces\CREDITS.md") -Destination (Join-Path $stageDir "PIECE-CREDITS.md") -Force

$fcLicenseCandidates = @(
    (Join-Path (Split-Path -Parent $FastChessExe) "..\LICENSE"),
    (Join-Path (Split-Path -Parent $FastChessExe) "LICENSE")
)
foreach ($lic in $fcLicenseCandidates) {
    if (Test-Path $lic) {
        Copy-Item -Path $lic -Destination (Join-Path $stageDir "FASTCHESS-LICENSE.txt") -Force
        break
    }
}

Write-Host "==> Creating portable archive $zipName..." -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $zipPath -CompressionLevel Optimal

$hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $zipName" | Set-Content -Path $sumsPath -Encoding ascii

$sizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
Write-Host "==> Done: $zipPath ($sizeMb MB)" -ForegroundColor Green
Write-Host "    SHA256: $hash"
