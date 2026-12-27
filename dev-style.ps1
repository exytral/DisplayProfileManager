param(
    [switch]$Check
)

$ErrorActionPreference = "Stop"
$mode = if ($Check) { "check" } else { "fix" }

Push-Location $PSScriptRoot
try {
    dotnet run --project tools/Style -- $mode
    $styleExitCode = $LASTEXITCODE
} finally {
    Pop-Location
}

exit $styleExitCode
