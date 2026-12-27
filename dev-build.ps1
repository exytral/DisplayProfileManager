param(
    [string]$Configuration = "Release",
    [ValidateSet("x86", "x64", "ARM64")]
    [string]$Platform,
    [switch]$NoLaunch
)

if (-not $Platform) {
    $Platform = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()) {
        "X86"   { "x86" }
        "X64"   { "x64" }
        "Arm64" { "ARM64" }
        default { throw "Unsupported OS architecture: $([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture)" }
    }
}

$Platform = switch ($Platform.ToLowerInvariant()) {
    "x86"   { "x86" }
    "x64"   { "x64" }
    "arm64" { "ARM64" }
}

$runtimeIdentifier = switch ($Platform) {
    "x86"   { "win-x86" }
    "x64"   { "win-x64" }
    "ARM64" { "win-arm64" }
}

$programFilesX86 = ${env:ProgramFiles(x86)}
if (-not $programFilesX86) {
    $programFilesX86 = Join-Path $env:SystemDrive "Program Files (x86)"
}

$vswhere = Join-Path $programFilesX86 "Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) {
    throw "vswhere.exe not found at $vswhere"
}

$vsRoot   = & $vswhere -latest -requires Microsoft.Component.MSBuild -property installationPath
$msbuild  = Join-Path $vsRoot "MSBuild\Current\Bin\MSBuild.exe"
$sln      = "$PSScriptRoot\DisplayProfileManager.sln"
$exe      = "$PSScriptRoot\DisplayProfileManager\bin\$Platform\$Configuration\DisplayProfileManager.exe"
$settings = "$env:APPDATA\DisplayProfileManager\Settings.json"

Write-Host "Building for $Platform ($runtimeIdentifier)..." -ForegroundColor Cyan

# Gracefully close any running dev instance before building
$devProcs = Get-CimInstance Win32_Process -Filter "Name = 'DisplayProfileManager.exe' AND CommandLine LIKE '%--dev%'"
if ($devProcs) {
    Write-Host "Requesting dev instance shutdown..." -ForegroundColor Yellow
    & $exe --exit | Out-Null

    $timeout = 10
    while ($timeout -gt 0) {
        $devProcs = Get-CimInstance Win32_Process -Filter "Name = 'DisplayProfileManager.exe' AND CommandLine LIKE '%--dev%'"
        if (-not $devProcs) {
            break
        }

        Start-Sleep -Milliseconds 100
        $timeout--
    }

    if ($devProcs) {
        Write-Host "Dev instance did not exit gracefully; terminating remaining process..." -ForegroundColor Red

        foreach ($p in $devProcs) {
            Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
        }
    }
}

# Check whether the shell extension should be re-enabled after the build
$shellMenuWasEnabled = $false
if (Test-Path $settings) {
    try {
        $json = Get-Content $settings -Raw | ConvertFrom-Json
        $shellMenuWasEnabled = $json.desktopContextMenu -eq $true
    } catch {
        Write-Host "Could not read Settings.json - shell menu state unknown." -ForegroundColor Yellow
    }
}

# Always attempt to unregister the shell extension
Write-Host "Unregistering shell extension for build..." -ForegroundColor Cyan
& $exe --unshell | Out-Null
$unshellExitCode = $LASTEXITCODE
if ($unshellExitCode -ne 0 -and $unshellExitCode -ne 2) {
    Write-Host "Shell extension teardown/reload failed; aborting before rebuild to avoid replacing a DLL that Explorer may still have mapped." -ForegroundColor Red
    exit 1
}

# Restore NuGet packages for solution via MSBuild
Write-Host "Restoring NuGet packages..." -ForegroundColor Cyan
& $msbuild $sln /t:Restore /p:Configuration=$Configuration /p:Platform=$Platform /p:RuntimeIdentifier=$runtimeIdentifier /v:minimal
if ($LASTEXITCODE -ne 0) {
    Write-Host "Restore failed." -ForegroundColor Red
    Start-Sleep -Seconds 5
    exit 1
}

# Build DisplayProfileManager.ShellExt
Write-Host "Building DisplayProfileManager.ShellExt $Configuration $Platform..." -ForegroundColor Cyan
& $msbuild $sln /t:DisplayProfileManager_ShellExt /p:Configuration=$Configuration /p:Platform=$Platform /v:minimal
if ($LASTEXITCODE -ne 0) {
    Write-Host "DisplayProfileManager.ShellExt build failed." -ForegroundColor Red
    Start-Sleep -Seconds 5
    exit 1
}

# Build the FreeSync module (x64 and x86)
$freeSyncModule = Join-Path (Split-Path $exe) "AmdVrr.dll"
$hasFreeSync = $Platform -in @("x64", "x86")
if ($hasFreeSync) {
    # Remove the previous module
    if (Test-Path $freeSyncModule) { Remove-Item $freeSyncModule -Force -ErrorAction Stop }

    Write-Host "Building AmdVrr $Configuration $Platform..." -ForegroundColor Cyan
    & $msbuild (Join-Path $PSScriptRoot "DisplayProfileManager.AmdVrr\AmdVrr.vcxproj") /p:Configuration=$Configuration /p:Platform=$(if ($Platform -eq "x86") { "Win32" } else { $Platform }) /v:minimal
    if ($LASTEXITCODE -ne 0) {
        Write-Host "AmdVrr build failed." -ForegroundColor Red
        Start-Sleep -Seconds 5
        exit 1
    }
}

# Build DisplayProfileManager
Write-Host "Building DisplayProfileManager $Configuration $Platform..." -ForegroundColor Cyan
& $msbuild $sln /t:DisplayProfileManager /p:Configuration=$Configuration /p:Platform=$Platform /p:RuntimeIdentifier=$runtimeIdentifier /p:SelfContained=false /v:minimal
if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed." -ForegroundColor Red
    Start-Sleep -Seconds 5
    exit 1
}

if ((Test-Path $freeSyncModule) -ne $hasFreeSync) {
    Write-Host "FreeSync module check failed: $freeSyncModule must exist for x64 and x86 builds only." -ForegroundColor Red
    Start-Sleep -Seconds 5
    exit 1
}

# Re-register shell extension if previously enabled
if ($shellMenuWasEnabled) {
    Write-Host "Re-registering shell extension..." -ForegroundColor Cyan
    & $exe --shell-dev | Out-Null

    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 2) {
        Write-Host "Shell extension registration failed." -ForegroundColor Red
        Start-Sleep -Seconds 5
        exit 1
    }
}

# Validate the built executable, then launch unless explicitly suppressed
if (-not (Test-Path $exe)) {
    Write-Host "Error: Executable not found at $exe" -ForegroundColor Red
    Start-Sleep -Seconds 5
    exit 1
}

if ($NoLaunch) {
    Write-Host "Skipping dev instance launch." -ForegroundColor DarkGray
} else {
    Write-Host "Launching dev instance..." -ForegroundColor Cyan
    Start-Process -FilePath $exe -ArgumentList "--dev"
}
