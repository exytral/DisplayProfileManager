# Downloads AMD's MIT-licensed ADLX SDK and verifies its SHA-256
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$commit = '58f816d5e2d362cdd8ab6962bda0d16d0705d79f'
$sha256 = '6DB296CC5EF153EA6D7870FF5C39A400B457319A8236D4F60788036498FA9975'
$folder = Join-Path $PSScriptRoot '.sdk'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$archive = Join-Path $folder 'sdk.zip'
if (-not (Test-Path $archive)) {
    Invoke-WebRequest "https://codeload.github.com/GPUOpen-LibrariesAndSDKs/ADLX/zip/$commit" -OutFile $archive
}
if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $sha256) {
    throw 'AMD SDK archive hash mismatch'
}
$source = Join-Path $folder "ADLX-$commit"
if (Test-Path $source) { Remove-Item $source -Recurse -Force }
Expand-Archive $archive -DestinationPath $folder -Force
