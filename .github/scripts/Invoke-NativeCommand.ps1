#Requires -Version 5.1
<#
.SYNOPSIS
    Runs a native command and captures its exit code and output.

.DESCRIPTION
    Windows PowerShell 5.1 turns a native command's redirected stderr into a
    terminating error while $ErrorActionPreference is 'Stop', even when the
    command succeeds. This function runs the command with 'Continue', captures
    stdout and stderr as text, and returns the exit code for the caller to
    check.

.PARAMETER Command
    The command to run: an executable name on PATH or a full path.

.PARAMETER Arguments
    Arguments passed to the command as separate strings.

.OUTPUTS
    PSCustomObject with ExitCode and Output (stdout plus stderr as text).
#>
function Invoke-NativeCommand {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Command,

        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    # Capture output while $ErrorActionPreference is 'Continue': under 'Stop'
    # Windows PowerShell 5.1 throws on redirected stderr even on success.
    # stdout and stderr are always captured together; callers decide what the
    # text means (for example, `git ls-remote --exit-code` returns 2 for a
    # missing ref and its output is parsed line by line).
    $previousErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $Command @Arguments 2>&1 | Out-String
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    if ($null -eq $output) { $output = '' }

    # A handled nonzero code must not leak into the step's process exit code;
    # callers check ExitCode explicitly instead.
    $global:LASTEXITCODE = 0

    [pscustomobject]@{
        ExitCode = $exitCode
        Output   = $output
    }
}
