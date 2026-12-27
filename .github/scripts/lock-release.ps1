# Makes a full release immutable 72 hours after it was published, then turns the repository setting off again
param(
    [Parameter(Mandatory)] [string] $Repository,
    [string] $Version,
    # Set by the timer: lock only this release page
    [string] $ReleaseId,
    [switch] $TurnOff
)

$ErrorActionPreference = 'Stop'

function Get-Releases {
    $lines = gh api "repos/$Repository/releases?per_page=100" --paginate --jq '.[]'
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the releases.' }

    $lines | ForEach-Object { $_ | ConvertFrom-Json } | Where-Object { -not $_.draft }
}

function Get-LatestId {
    $id = gh api "repos/$Repository/releases/latest" --jq '.id'
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the latest release.' }

    "$id"
}

function Invoke-Setting([string[]] $Options) {
    if (-not $env:RELEASE_LOCK_TOKEN) { throw 'The release-lock environment has no RELEASE_LOCK_TOKEN secret.' }

    # The setting needs administration access, which the workflow's own token never has
    $token = $env:GH_TOKEN
    try {
        $env:GH_TOKEN = $env:RELEASE_LOCK_TOKEN
        gh api "repos/$Repository/immutable-releases" @Options
        if ($LASTEXITCODE -ne 0) { throw 'The immutable releases setting did not respond. Check RELEASE_LOCK_TOKEN.' }
    }
    finally {
        $env:GH_TOKEN = $token
    }
}

function Disable-Setting {
    foreach ($wait in 1, 2, 4, 8, 0) {
        try {
            Invoke-Setting '--method', 'DELETE' | Out-Null
            if ((Invoke-Setting '--jq', '.enabled') -eq 'false') { return }
        }
        catch {
            Write-Host $_
        }

        Start-Sleep $wait
    }

    throw 'Immutable releases could not be turned off. Turn the setting off before the next release.'
}

function Get-Identity($Release) {
    $files = $Release.assets | Sort-Object id | ForEach-Object { "$($_.id) $($_.name) $($_.digest)" }
    @($Release.tag_name, $Release.name, $Release.body, $Release.prerelease, $Release.published_at) + $files -join "`n"
}

if ($TurnOff) {
    Disable-Setting
    exit 0
}

if ($Version -notmatch '^v?\d+\.\d+\.\d+$') { throw "'$Version' is not a version such as 1.2.3." }

$enabled = Invoke-Setting '--jq', '.enabled'
Write-Host "Immutable releases are $($enabled -eq 'true' ? 'on' : 'off')."

$before = @(Get-Releases)
$release = @($before | Where-Object { $_.tag_name.TrimStart('v') -eq $Version.TrimStart('v') -and (-not $ReleaseId -or "$($_.id)" -eq $ReleaseId) })
if ($release.Count -gt 1) { throw "Expected one published release for $Version, found $($release.Count)." }

$release = $release | Select-Object -First 1
$reason = if (-not $release) { 'that release does not exist' }
elseif ($release.immutable) { 'it is already immutable' }
elseif ($release.prerelease) { 'it is still a prerelease' }
elseif (([DateTime]::UtcNow - ([DateTime]$release.published_at).ToUniversalTime()).TotalHours -lt 72) { 'it was published less than 72 hours ago' }
if ($reason) {
    Write-Host "Nothing to lock for ${Version}: $reason."
    exit 0
}

$latestId = Get-LatestId
try {
    Invoke-Setting '--method', 'PUT' | Out-Null

    # Without make_latest, saving an older release could make it the latest one
    $makeLatest = "$($release.id)" -eq $latestId ? 'true' : 'false'
    gh api --method PATCH "repos/$Repository/releases/$($release.id)" -f "make_latest=$makeLatest" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not save $Version." }
}
finally {
    Disable-Setting
}

$after = @(Get-Releases)
$locked = $after | Where-Object id -EQ $release.id
if (-not $locked.immutable) { throw "$Version is not immutable after the save." }
if ((Get-Identity $locked) -cne (Get-Identity $release)) { throw "The notes or files of $Version changed during the lock." }
if ((Get-LatestId) -ne $latestId) { throw 'The latest release changed during the lock.' }

$expected = @($before | Where-Object { $_.immutable -or $_.id -eq $release.id }).id
$early = $after | Where-Object { $_.immutable -and $_.id -notin $expected }
if ($early) { throw "$(@($early).tag_name -join ', ') became immutable too." }

Write-Host "$Version is now immutable."
