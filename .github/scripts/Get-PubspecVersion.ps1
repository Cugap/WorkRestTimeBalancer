#Requires -Version 5.1
<#
.SYNOPSIS
    Reads the release version from app/pubspec.yaml into a step output.

.DESCRIPTION
    Parses the first `version:` line in app/pubspec.yaml, strips an optional
    `+build` suffix, validates the x.y.z form, prints the version and build
    number, and appends `version=<version>` to the GitHub Actions output file
    named by GITHUB_OUTPUT.

.OUTPUTS
    None. Writes `version=<version>` to $env:GITHUB_OUTPUT.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$pubspecPath = Join-Path $PWD 'app/pubspec.yaml'
$match = Select-String -Path $pubspecPath -Pattern '^\s*version:\s*(\S+)\s*(?:#.*)?$' | Select-Object -First 1
if (-not $match) {
    throw "No 'version:' line found in app/pubspec.yaml."
}
$rawVersion = $match.Matches[0].Groups[1].Value
$version = ($rawVersion -split '\+', 2)[0]
if ($version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Invalid version '$rawVersion' in app/pubspec.yaml: expected x.y.z with an optional +build suffix."
}
Write-Host "Version from pubspec.yaml: $version; build number: $env:GITHUB_RUN_NUMBER."
[System.IO.File]::AppendAllText(
    $env:GITHUB_OUTPUT,
    "version=$version`n",
    (New-Object System.Text.UTF8Encoding($false))
)
