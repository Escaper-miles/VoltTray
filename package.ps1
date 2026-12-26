param(
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $root "dist"
$releaseDir = Join-Path $distDir "release"
$stageDir = Join-Path $releaseDir "VoltTray-v$Version"
$zipPath = Join-Path $releaseDir "VoltTray-v$Version-win-x64.zip"
$standaloneExe = Join-Path $releaseDir "VoltTray.exe"
$checksumFile = Join-Path $releaseDir "SHA256SUMS.txt"

# 1. Build fresh binary
& (Join-Path $root "build.ps1")
if ($LASTEXITCODE -ne 0) {
    throw "build.ps1 failed"
}

$builtExe = Join-Path $distDir "VoltTray.exe"
if (-not (Test-Path $builtExe)) {
    throw "Built binary not found at $builtExe"
}

# 2. Run automated self-test before packaging
$testLog = Join-Path $distDir "selftest_release.txt"
$proc = Start-Process -FilePath $builtExe -ArgumentList "--self-test", "--out=$testLog" -Wait -PassThru
if ($proc.ExitCode -ne 0) {
    throw "Self-test failed with exit code $($proc.ExitCode)"
}
Remove-Item $testLog -Force -ErrorAction SilentlyContinue
Get-ChildItem -Path $distDir -Filter "preview_*.png" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

# 3. Prepare clean staging directory
if (Test-Path $releaseDir) {
    Remove-Item $releaseDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

Copy-Item $builtExe (Join-Path $stageDir "VoltTray.exe") -Force
Copy-Item (Join-Path $root "README.md") (Join-Path $stageDir "README.md") -Force
Copy-Item (Join-Path $root "LICENSE") (Join-Path $stageDir "LICENSE") -Force
if (Test-Path (Join-Path $root "docs\custom_usb_protocols.example.json")) {
    Copy-Item (Join-Path $root "docs\custom_usb_protocols.example.json") (Join-Path $stageDir "custom_usb_protocols.example.json") -Force
}

# 4. Create ZIP archive & standalone exe copy
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Copy-Item $builtExe $standaloneExe -Force
Remove-Item $stageDir -Recurse -Force

# 5. Generate SHA-256 checksums
$zipHash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$exeHash = (Get-FileHash -Path $standaloneExe -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = @(
    "$zipHash  $(Split-Path -Leaf $zipPath)",
    "$exeHash  $(Split-Path -Leaf $standaloneExe)"
)
[System.IO.File]::WriteAllLines($checksumFile, $sums, [System.Text.UTF8Encoding]::new($false))

Write-Host "Release package ready in: $releaseDir" -ForegroundColor Green
Get-ChildItem $releaseDir | Select-Object Name, Length | Format-Table -AutoSize
