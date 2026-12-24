# Checks the app and addon versions against docs/adr/0002, rule 6: one numbering, and the addon's version
# moves only when the addon changes, then to the app's version. Stops (throws) when a rule is broken.
#
#   ./scripts/check-addon-version.ps1 [-Root <repo folder>]
#
# Always: the addon's ## Version is no higher than the app's <Version>.
# Where release tags are (the public repo: its release workflow, and scripts/release-public.cs before it
# pushes), against the last release tag before HEAD:
#   - the addon's files changed (beyond its ## Version line): its version must be the app's version;
#   - they didn't: its version must be the one it had at that tag.
# The dev repo has no release tags, so there only the first check runs.
param([string]$Root = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'

$csproj = Join-Path $Root 'app\src\YapOMatic\YapOMatic.csproj'
$toc = Join-Path $Root 'addon\YapOMatic\YapOMatic.toc'
$app = ([xml](Get-Content $csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$addon = (Select-String -Path $toc -Pattern '^## Version:\s*(.+)$').Matches[0].Groups[1].Value.Trim()
if ([version]$addon -gt [version]$app) { throw "The addon's version $addon is higher than the app's $app." }

$origin = git -C $Root remote get-url origin 2>$null
if ($origin -notmatch 'ghaus24/Yap-o-Matic(\.git)?$') {
    Write-Host "App $app, addon $addon. The addon's bump is checked in the public repo, where the release tags are."
    return
}
$base = git -C $Root describe --tags --abbrev=0 --match 'v*' --exclude '*-test*' 'HEAD^' 2>$null
if (-not $base) { Write-Host "App $app, addon $addon. No earlier release tag to compare with."; return }

$was = ((git -C $Root show "${base}:addon/YapOMatic/YapOMatic.toc") -match '^## Version:' | Select-Object -First 1) -replace '^## Version:\s*', ''
# Changed lines in the addon since that tag, leaving out the version line itself.
$changed = git -C $Root diff --no-color --unified=0 $base -- addon/ |
    Where-Object { $_ -match '^[+-]' -and $_ -notmatch '^(\+\+\+|---) ' -and $_ -notmatch '^[+-]## Version:' }
if ($changed) {
    if ($addon -ne $app) { throw "The addon changed since $base, so its ## Version must be the app's $app, not $addon." }
    Write-Host "App $app; the addon changed since $base and is $addon too."
} else {
    if ($addon -ne $was.Trim()) { throw "The addon didn't change since $base, so its ## Version stays $($was.Trim()), not $addon." }
    Write-Host "App $app; the addon is unchanged since $base and stays $addon."
}
