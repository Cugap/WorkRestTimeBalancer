#Requires -Version 5.1
<#
.SYNOPSIS
    Проверяет пакеты WorkRestTimeBalancer: анализ и тесты.

.DESCRIPTION
    Одна команда из корня репозитория ставит зависимости и запускает анализатор
    и тесты сначала для core, затем для app. При успехе печатается только итог
    «core: OK» и «app: OK»; при первом падении показываются пакет, упавшая
    команда и вывод этого шага, после чего скрипт завершается с ненулевым кодом.
    Если нужного инструмента нет в PATH, скрипт так же печатает пакет, команду
    и сообщение «<tool> не найден в PATH».

.EXAMPLE
    .\check.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot

# Обход stderr Windows PowerShell 5.1 общий с шагами workflow: одна реализация
# на весь репозиторий.
. (Join-Path $root '.github/scripts/Invoke-NativeCommand.ps1')

# Пакеты и шаги проверки: у каждого пакета один инструмент и список команд.
$packages = @(
    [pscustomobject]@{
        Name = 'core'
        Directory = Join-Path $root 'core'
        Tool = 'dart'
        Steps = @(
            @('pub', 'get'),
            @('analyze'),
            @('test', '--reporter', 'failures-only')
        )
    },
    [pscustomobject]@{
        Name = 'app'
        Directory = Join-Path $root 'app'
        Tool = 'flutter'
        Steps = @(
            @('pub', 'get'),
            @('analyze'),
            @('test', '--reporter', 'failures-only')
        )
    }
)

function Write-CheckFailure {
    param(
        [string]$Package,
        [string]$Command,
        [string[]]$Arguments,
        [string]$Message,
        [object[]]$Output
    )

    Write-Host ''
    Write-Host "${Package}: FAILED" -ForegroundColor Red
    Write-Host "  $Command $($Arguments -join ' ')" -ForegroundColor Red

    if ($Message) {
        Write-Host "  $Message" -ForegroundColor Red
    }

    $lines = @($Output)
    if ($lines.Count -gt 0) {
        Write-Host ''
        foreach ($line in $lines) {
            Write-Host $line
        }
    }
}

function Invoke-CheckStep {
    param(
        [string]$Package,
        [string]$Directory,
        [string]$Command,
        [string[]]$Arguments
    )

    # Get-Command не даёт исключению CommandNotFoundException вырваться наружу:
    # об отсутствии инструмента сообщаем в том же формате, что и о падении шага.
    if (-not (Get-Command $Command -ErrorAction SilentlyContinue)) {
        Write-CheckFailure -Package $Package -Command $Command -Arguments $Arguments -Message "$Command не найден в PATH"
        exit 1
    }

    Push-Location $Directory
    try {
        # Нативная команда запускается общим Invoke-NativeCommand: он собирает
        # stdout и stderr и возвращает код, не превращая stderr в исключение
        # при $ErrorActionPreference = 'Stop'.
        $result = Invoke-NativeCommand -Command $Command -Arguments $Arguments
    }
    finally {
        Pop-Location
    }

    if ($result.ExitCode -ne 0) {
        Write-CheckFailure -Package $Package -Command $Command -Arguments $Arguments -Output $result.Output
        exit $result.ExitCode
    }
}

foreach ($package in $packages) {
    foreach ($step in $package.Steps) {
        Invoke-CheckStep -Package $package.Name -Directory $package.Directory -Command $package.Tool -Arguments $step
    }
    Write-Host "$($package.Name): OK" -ForegroundColor Green
}
