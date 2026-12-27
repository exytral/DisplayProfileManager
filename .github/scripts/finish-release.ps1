# Marks a published prerelease as the latest release and shortens the notes of the release before it
param(
    [Parameter(Mandatory)] [string] $Repository,
    [Parameter(Mandatory)] [string] $Version,
    [switch] $ShortenOnly,
    # Set by the timer: promote only this release page, and only after three days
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

# Tells the workflow whether the promoted release is safe to lock, even if shortening the older notes fails later
function Set-Confirmed($Value) {
    if ($env:GITHUB_OUTPUT) { Add-Content $env:GITHUB_OUTPUT "confirmed=$Value" }
}

function Confirm-Latest($Id, $Identity) {
    Set-Confirmed 'false'
    $release = Get-Releases | Where-Object id -EQ $Id
    $latestId = gh api "repos/$Repository/releases/latest" --jq '.id'
    if ($release.prerelease -or "$latestId" -ne "$Id") { throw "$wanted is not the latest full release after the update." }
    if ((Get-Identity $release) -cne $Identity) { throw "The notes or files of $wanted changed during the update." }

    Set-Confirmed 'true'
}

if ($Version -notmatch '^v?\d+\.\d+\.\d+$') { throw "'$Version' is not a version such as 1.2.3." }

$wanted = [version]$Version.TrimStart('v')
$releases = @(Get-Releases)

if ($ReleaseId) {
    $timed = $releases | Where-Object { "$($_.id)" -eq $ReleaseId -and $_.version -eq $wanted }
    $newer = $releases | Where-Object { -not $_.prerelease -and $_.version -gt $wanted }
    if (-not $timed -or -not $timed.prerelease -or $newer) {
        Write-Host "The timer for $wanted has nothing to do: its release was deleted, already promoted, or replaced by a newer one."
        exit 0
    }

    $age = [DateTime]::UtcNow - ([DateTime]$timed.published_at).ToUniversalTime()
    if ($age.TotalHours -lt 72) { throw "$wanted was published less than 72 hours ago. Check the wait timer of the promote-after-72-hours environment." }
}

$current = $releases | Where-Object version -EQ $wanted
if (@($current).Count -ne 1) { throw "Expected one published release for $wanted, found $(@($current).Count)." }

if (-not $ShortenOnly) {
    $newer = $releases | Where-Object { -not $_.prerelease -and $_.version -gt $wanted }
    if ($newer) { throw "$wanted is older than the full release $(@($newer)[0].version)." }

    $before = Get-Identity $current
    Set-Release $current.id @{ prerelease = $false; make_latest = 'true' }

    Confirm-Latest $current.id $before
    Write-Host "$wanted is now the latest release."
}

$previous = $releases |
    Where-Object { -not $_.prerelease -and $_.version -lt $wanted } |
    Sort-Object version -Descending |
    Select-Object -First 1
if (-not $previous) {
    Write-Host 'There is no earlier full release.'
    exit 0
}

$body = [string]$previous.body
$heading = [regex]::Match($body, '(?m)^##\s+' + [regex]::Escape($previous.version) + '(?![\d.])[ \t]*(?:[—:-][ \t]*)?(?<title>[^\r\n]*)')
if (-not $heading.Success) { throw "The notes of $($previous.version) have no heading for that version." }

if ([regex]::Match($body, '(?m)^##\s').Index -eq $heading.Index) {
    Write-Host "The notes of $($previous.version) are already short."
    exit 0
}

$title = $heading.Groups['title'].Value.Trim()
$previous.name = $title ? "$($previous.version): $title" : "$($previous.version)"
$previous.body = $body.Substring($heading.Index).Trim()
Set-Release $previous.id @{ name = $previous.name; body = $previous.body }

$reread = Get-Releases | Where-Object id -EQ $previous.id
if ($reread.prerelease -or (Get-Identity $reread) -cne (Get-Identity $previous)) { throw "$($previous.version) does not match its shortened notes after the update." }
if (-not $ShortenOnly) { Confirm-Latest $current.id $before }

Write-Host "Shortened the notes of $($previous.version)."
