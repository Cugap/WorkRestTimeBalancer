#Requires -Version 5.1
<#
.SYNOPSIS
    Проверяет пакеты WorkRestTimeBalancer: анализ и тесты.

.DESCRIPTION
    Одна команда из корня репозитория ставит зависимости и запускает анализатор
    и тесты сначала для core, затем для app. При успехе печатается только итог
    «core: OK» и «app: OK»; при первом падении показываются пакет, упавшая
    команда и вывод этого шага, после чего скрипт завершается с ненулевым кодом.

.EXAMPLE
    .\check.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$coreDir = Join-Path $root 'core'
$appDir = Join-Path $root 'app'

function Invoke-CheckStep {
    param(
        [string]$Package,
        [string]$Directory,
        [string]$Command,
        [string[]]$Arguments
    )

    Push-Location $Directory
    try {
        # В Windows PowerShell 5.1 перенаправление stderr нативной команды
        # при $ErrorActionPreference = 'Stop' превращается в исключение,
        # даже если команда завершилась успешно. На время вызова собираем
        # вывод в переменную, а результат проверяем по $LASTEXITCODE.
        $previousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $output = & $Command @Arguments 2>&1
            $exitCode = $LASTEXITCODE
        }
        finally {
            $ErrorActionPreference = $previousErrorActionPreference
        }
    }
    finally {
        Pop-Location
    }

    if ($exitCode -ne 0) {
        Write-Host ''
        Write-Host "${Package}: FAILED" -ForegroundColor Red
        Write-Host "  $Command $($Arguments -join ' ')" -ForegroundColor Red

        $lines = @($output)
        if ($lines.Count -gt 0) {
            Write-Host ''
            foreach ($line in $lines) {
                Write-Host $line
            }
        }

        exit $exitCode
    }
}

Invoke-CheckStep -Package 'core' -Directory $coreDir -Command 'dart' -Arguments @('pub', 'get')
Invoke-CheckStep -Package 'core' -Directory $coreDir -Command 'dart' -Arguments @('analyze')
Invoke-CheckStep -Package 'core' -Directory $coreDir -Command 'dart' -Arguments @('test', '--reporter', 'failures-only')
Write-Host 'core: OK' -ForegroundColor Green

Invoke-CheckStep -Package 'app' -Directory $appDir -Command 'flutter' -Arguments @('pub', 'get')
Invoke-CheckStep -Package 'app' -Directory $appDir -Command 'flutter' -Arguments @('analyze')
Invoke-CheckStep -Package 'app' -Directory $appDir -Command 'flutter' -Arguments @('test', '--reporter', 'failures-only')
Write-Host 'app: OK' -ForegroundColor Green
