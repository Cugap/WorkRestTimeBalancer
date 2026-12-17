#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the final release asset file name for a platform and build.

.DESCRIPTION
    Single source of the release asset naming rule shared by the build jobs'
    packaging steps and the release validation step:
    work_rest_time_balancer-<version>-build.<build>-<suffix>.

.PARAMETER Version
    Release version in x.y.z form, as read from app/pubspec.yaml.

.PARAMETER BuildNumber
    Workflow run number used as the build number.

.PARAMETER Platform
    Target platform: android, windows or linux.

.OUTPUTS
    The final asset file name as a string.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $true)]
    [string]$BuildNumber,

    [Parameter(Mandatory = $true)]
    [ValidateSet('android', 'windows', 'linux')]
    [string]$Platform
)

$ErrorActionPreference = 'Stop'

$suffix = switch ($Platform) {
    'android' { 'android.apk' }
    'windows' { 'windows-x64.zip' }
    'linux'   { 'linux-x64.tar.gz' }
}

Write-Output "work_rest_time_balancer-$Version-build.$BuildNumber-$suffix"
