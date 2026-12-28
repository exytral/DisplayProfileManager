# Makes a published prerelease the latest release, and turns the ones before it into older full releases with short notes
param(
    [Parameter(Mandatory)] [string] $Repository,
    [Parameter(Mandatory)] [string] $Version,
    [switch] $ShortenOnly,
    # Set by the timer: promote only this release page, only after three days, and not before a newer release that holds it back
    [string] $ReleaseId
)

$ErrorActionPreference = 'Stop'

function Get-Releases {
    $lines = gh api "repos/$Repository/releases?per_page=100" --paginate --jq '.[]'
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the releases.' }

    $lines | ForEach-Object { $_ | ConvertFrom-Json } |
        Where-Object { -not $_.draft -and $_.tag_name -match '^v?\d+\.\d+\.\d+$' } |
        ForEach-Object { $_ | Add-Member -PassThru -NotePropertyName version -NotePropertyValue ([version]$_.tag_name.TrimStart('v')) }
}

function Set-Release($Id, $Values) {
    $path = New-TemporaryFile
    try {
        [System.IO.File]::WriteAllText($path, ($Values | ConvertTo-Json -Compress), [System.Text.UTF8Encoding]::new($false))
        gh api --method PATCH "repos/$Repository/releases/$Id" --input "$path" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Could not update release $Id." }
    }
    finally {
        Remove-Item $path
    }
}

function Get-Identity($Release) {
    $files = $Release.assets | Sort-Object id | ForEach-Object { "$($_.id) $($_.name) $($_.digest)" }
    @($Release.tag_name, $Release.name, $Release.body) + $files -join "`n"
}

function Set-LockList($Items) {
    # Lets the workflow lock a confirmed release even if shortening the older notes fails later
    $list = $Items ? (ConvertTo-Json @($Items | ForEach-Object { @{ version = "$($_.version)"; id = "$($_.id)" } }) -Compress) : ''
    if ($env:GITHUB_OUTPUT) { Add-Content $env:GITHUB_OUTPUT "lock=$list" }
}

function Get-Series($Version) { "$($Version.Major).$($Version.Minor)" }

# A release can hold back the timers of the ones before it, so they are locked together with it
function Get-Unlocked {
    $releases | Where-Object {
        -not $_.prerelease -and -not $_.immutable -and $_.version -le $wanted -and
        ((Get-Series $_.version) -eq $series -or $_.id -in $finished)
    }
}

# The release workflow writes a manual choice into the notes; without one, only a fix release holds back the ones before it
function Test-HoldsEarlier($Release) {
    $choice = [regex]::Match([string]$Release.body, '<!-- earlier-prereleases: (hold|independent) -->')
    $choice.Success ? $choice.Groups[1].Value -eq 'hold' : (Get-Series $Release.version) -eq $series
}

function Confirm-Latest($Id, $Identity) {
    Set-LockList $null
    $release = Get-Releases | Where-Object id -EQ $Id
    $latestId = gh api "repos/$Repository/releases/latest" --jq '.id'
    if ($release.prerelease -or "$latestId" -ne "$Id") { throw "$wanted is not the latest full release after the update." }
    if ((Get-Identity $release) -cne $Identity) { throw "The notes or files of $wanted changed during the update." }

    Set-LockList $release
}

if ($Version -notmatch '^v?\d+\.\d+\.\d+$') { throw "'$Version' is not a version such as 1.2.3." }

$wanted = [version]$Version.TrimStart('v')
$series = Get-Series $wanted
$finished = @()
$releases = @(Get-Releases)

$current = @($releases | Where-Object version -EQ $wanted)
$newer = @($releases | Where-Object version -GT $wanted)
$newerFull = @($newer | Where-Object { -not $_.prerelease })

if ($ReleaseId) {
    $current = @($current | Where-Object { "$($_.id)" -eq $ReleaseId })
    if (-not $current) {
        Write-Host "The timer for $wanted has nothing to do: its release was deleted."
        exit 0
    }

    if (-not $current[0].prerelease) {
        Set-LockList (Get-Unlocked)
        Write-Host "The timer for $wanted has nothing to promote: it is already a full release."
        exit 0
    }

    $holder = $newer | Where-Object { $_.prerelease -and (Test-HoldsEarlier $_) } | Select-Object -First 1
    if ($holder -and -not $newerFull) {
        Write-Host "$wanted stays a prerelease until $($holder.version) is promoted."
        exit 0
    }

    $age = [DateTime]::UtcNow - ([DateTime]$current[0].published_at).ToUniversalTime()
    if ($age.TotalHours -lt 72) { throw "$wanted was published less than 72 hours ago. Check the wait timer of the promote-after-72-hours environment." }
}

if ($current.Count -ne 1) { throw "Expected one published release for $wanted, found $($current.Count)." }

$current = $current[0]
if ($newerFull) {
    if (-not $current.prerelease) { throw "$wanted is older than the full release $($newerFull[0].version)." }

    # A newer release was promoted first, so this one only becomes an older full release
    $current = $newerFull | Sort-Object version -Descending | Select-Object -First 1
    $wanted = $current.version
    $ShortenOnly = $true
}

if (-not $ShortenOnly) {
    $before = Get-Identity $current
    Set-Release $current.id @{ prerelease = $false; make_latest = 'true' }

    Confirm-Latest $current.id $before
    $current.prerelease = $false
    Write-Host "$wanted is now the latest release."
}

$older = @($releases | Where-Object version -LT $wanted | Sort-Object version -Descending)
$previous = $older | Where-Object { -not $_.prerelease } | Select-Object -First 1
$changed = @($older | Where-Object { $_.prerelease -or $_.id -eq $previous.id })
if (-not $changed) { Write-Host 'There is no earlier full release.' }

foreach ($release in $changed) {
    $body = [string]$release.body
    $heading = [regex]::Match($body, '(?m)^##\s+' + [regex]::Escape($release.version) + '(?![\d.])[ \t]*(?:[—:-][ \t]*)?(?<title>[^\r\n]*)')
    if (-not $heading.Success) { throw "The notes of $($release.version) have no heading for that version." }

    if (-not $release.prerelease -and [regex]::Match($body, '(?m)^##\s').Index -eq $heading.Index) {
        Write-Host "The notes of $($release.version) are already short."
        continue
    }

    $title = $heading.Groups['title'].Value.Trim()
    $release.name = $title ? "$($release.version): $title" : "$($release.version)"
    $release.body = $body.Substring($heading.Index).Trim()
    if ($release.prerelease) { $finished += $release.id }
    $release.prerelease = $false
    Set-Release $release.id @{ name = $release.name; body = $release.body; prerelease = $false; make_latest = 'false' }

    $reread = Get-Releases | Where-Object id -EQ $release.id
    if ($reread.prerelease -or (Get-Identity $reread) -cne (Get-Identity $release)) {
        throw "$($release.version) does not match its shortened notes after the update."
    }

    Set-LockList (Get-Unlocked)
    Write-Host "$($release.version) is an older full release with short notes."
}

if (-not $ShortenOnly) { Confirm-Latest $current.id $before }
Set-LockList (Get-Unlocked)
