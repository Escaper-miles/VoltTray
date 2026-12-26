param(
    [switch]$DebugBuild
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx "csc.exe"
$winmd = "C:\Windows\System32\WinMetadata"
$outDir = Join-Path $root "dist"
$outExe = Join-Path $outDir "VoltTray.exe"

if (-not (Test-Path $csc)) {
    throw "Cannot find .NET Framework C# compiler at $csc"
}

if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}

# Clean up any leftover old executables from previous hot-rebuilds
Get-ChildItem -Path $outDir -Filter "VoltTray.old*.exe" -ErrorAction SilentlyContinue | ForEach-Object {
    Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue
}

# If VoltTray.exe is currently running, Windows allows renaming it so the new build can be written immediately
if (Test-Path $outExe) {
    try {
        $fs = [System.IO.File]::Open($outExe, 'Open', 'ReadWrite', 'None')
        $fs.Close()
    } catch {
        $stamp = Get-Date -Format "yyyyMMddHHmmss"
        $backup = Join-Path $outDir "VoltTray.old.$stamp.exe"
        Write-Host "VoltTray.exe is currently running; moving running binary to $(Split-Path -Leaf $backup)..." -ForegroundColor Yellow
        Move-Item -Path $outExe -Destination $backup -Force
    }
}

$sources = Get-ChildItem -Path (Join-Path $root "src") -Recurse -Filter "*.cs" | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) {
    throw "No .cs source files found under src/"
}

$refs = @(
    "$fx\System.dll",
    "$fx\System.Core.dll",
    "$fx\System.Drawing.dll",
    "$fx\System.Windows.Forms.dll",
    "$fx\System.Xaml.dll",
    "$fx\System.Xml.dll",
    "$fx\System.Runtime.dll",
    "$fx\System.Runtime.Serialization.dll",
    "$fx\System.Runtime.WindowsRuntime.dll",
    "$fx\System.Runtime.InteropServices.WindowsRuntime.dll",
    "$fx\WPF\WindowsBase.dll",
    "$fx\WPF\PresentationCore.dll",
    "$fx\WPF\PresentationFramework.dll"
)

# Add WinRT metadata if present on Windows 10/11 for BLE GATT support
$winmdFiles = @(
    "Windows.Foundation.winmd",
    "Windows.Devices.winmd",
    "Windows.Storage.winmd",
    "Windows.Gaming.winmd"
)
$hasWinRt = $true
foreach ($w in $winmdFiles) {
    $wp = Join-Path $winmd $w
    if (Test-Path $wp) {
        $refs += $wp
    } else {
        $hasWinRt = $false
    }
}

$argsList = New-Object System.Collections.Generic.List[string]
$argsList.Add("/nologo")
$argsList.Add("/target:winexe")
$argsList.Add("/platform:anycpu")
$argsList.Add("/codepage:65001")
$argsList.Add("/utf8output")
$argsList.Add("/win32manifest:" + (Join-Path $root "app.manifest"))
$argsList.Add("/out:" + $outExe)

if ($DebugBuild) {
    $argsList.Add("/debug:full")
    $argsList.Add("/define:DEBUG;TRACE" + ($(if ($hasWinRt) { ";HAS_WINRT" } else { "" })))
} else {
    $argsList.Add("/optimize+")
    $argsList.Add("/define:TRACE" + ($(if ($hasWinRt) { ";HAS_WINRT" } else { "" })))
}

foreach ($r in $refs) {
    $argsList.Add("/reference:" + $r)
}

foreach ($s in $sources) {
    $argsList.Add($s)
}

$rspFile = Join-Path $outDir "build.rsp"
[System.IO.File]::WriteAllLines($rspFile, $argsList.ToArray(), [System.Text.UTF8Encoding]::new($false))

Write-Host "Building VoltTray ($($sources.Count) source files)..." -ForegroundColor Cyan
& $csc "@$rspFile"
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0) {
    throw "csc.exe failed with exit code $exitCode"
}

Remove-Item $rspFile -Force -ErrorAction SilentlyContinue
$info = Get-Item $outExe
Write-Host "Build succeeded: $($info.FullName) ($([Math]::Round($info.Length / 1KB, 1)) KB)" -ForegroundColor Green
