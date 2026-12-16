#Requires -Version 5.1
<#
.SYNOPSIS
    Собирает приложения WorkRestTimeBalancer и складывает готовые файлы в dist/.

.DESCRIPTION
    Одна команда из корня репозитория собирает Android APK, Windows-сборку
    и/или Linux-сборку. Результат всегда оказывается в одной папке dist/ в
    корне репозитория:

        dist/android/work_rest_time_balancer-release.apk
        dist/windows/work_rest_time_balancer/work_rest_time_balancer.exe
        dist/linux/work_rest_time_balancer/work_rest_time_balancer

    На Windows -Target all собирает Android и Windows, на Linux — только Linux.

.PARAMETER Target
    all (по умолчанию), android, windows или linux.

.PARAMETER Mode
    release (по умолчанию) или debug.

.PARAMETER SplitPerAbi
    Для release-сборки Android сделать отдельные APK под каждую ABI.

.PARAMETER BuildName
    Необязательная версия в формате x.y.z. Если задана, передаётся в
    flutter build apk, flutter build windows и flutter build linux как
    --build-name и переопределяет версию из app/pubspec.yaml.

.PARAMETER BuildNumber
    Необязательный номер сборки. Если задан, передаётся в flutter build apk,
    flutter build windows и flutter build linux как --build-number. На Android
    это versionCode, в Windows — четвёртая часть файловой версии, в Linux —
    номер сборки.

.EXAMPLE
    .\build.ps1

.EXAMPLE
    .\build.ps1 -Mode debug -Target windows

.EXAMPLE
    .\build.ps1 -Target android -SplitPerAbi

.EXAMPLE
    .\build.ps1 -Target android -BuildName 1.0.0 -BuildNumber 999

.EXAMPLE
    pwsh ./build.ps1 -Target linux -BuildName 1.0.0 -BuildNumber 999
#>
[CmdletBinding()]
param(
    [ValidateSet('all', 'android', 'windows', 'linux')]
    [string]$Target = 'all',

    [ValidateSet('debug', 'release')]
    [string]$Mode = 'release',

    [switch]$SplitPerAbi,

    [string]$BuildName,

    [string]$BuildNumber
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$appDir = Join-Path $root 'app'
$distDir = Join-Path $root 'dist'
$mode = $Mode.ToLowerInvariant()

# Windows PowerShell 5.1 не знает $IsLinux; там хост заведомо не Linux, а
# фолбэк по платформе покрывает остальные Unix-хосты.
function Test-IsLinuxHost {
    if (Test-Path variable:IsLinux) {
        return [bool]$IsLinux
    }
    return [System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Unix
}

# Собирает путь из базовой папки и частей через Join-Path, чтобы скрипт
# работал с разделителями текущей ОС под pwsh на Linux.
function Join-PathParts {
    param(
        [string]$Base,
        [string[]]$Parts
    )

    $path = $Base
    foreach ($part in $Parts) {
        $path = Join-Path $path $part
    }
    return $path
}

$isLinuxHost = Test-IsLinuxHost

if ($Target -eq 'linux' -and -not $isLinuxHost) {
    throw 'Цель linux собирается только на Linux-хосте: Flutter не кросс-компилирует Linux с Windows. Запустите pwsh ./build.ps1 -Target linux на Linux или в Linux-контейнере.'
}

if (-not (Test-Path (Join-Path $appDir 'pubspec.yaml'))) {
    throw "Не найден Flutter-проект: $appDir"
}

if (-not (Get-Command flutter -ErrorAction SilentlyContinue)) {
    throw 'flutter не найден в PATH. Установите Flutter: https://docs.flutter.dev/get-started/install'
}

function Invoke-Flutter {
    param([string[]]$FlutterArguments)

    Write-Host ''
    Write-Host "> flutter $($FlutterArguments -join ' ')" -ForegroundColor Cyan
    & flutter @FlutterArguments
    if ($LASTEXITCODE -ne 0) {
        throw "flutter $($FlutterArguments -join ' ') завершился с кодом $LASTEXITCODE"
    }
}

function Copy-BuildOutput {
    param(
        [string]$Source,
        [string]$Destination
    )

    if (-not (Test-Path $Source)) {
        throw "Не найдена папка сборки: $Source"
    }

    if (Test-Path $Destination) {
        Remove-Item $Destination -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Destination) | Out-Null

    Copy-Item -Path $Source -Destination $Destination -Recurse -Force
}

$buildAndroid = ($Target -eq 'android') -or ($Target -eq 'all' -and -not $isLinuxHost)
$buildWindows = ($Target -eq 'windows') -or ($Target -eq 'all' -and -not $isLinuxHost)
$buildLinux = ($Target -eq 'linux') -or ($Target -eq 'all' -and $isLinuxHost)

Push-Location $appDir
try {
    Invoke-Flutter -FlutterArguments @('pub', 'get')

    # Параметры версии нужны CI, чтобы подставить версию из pubspec и
    # монотонный номер сборки, не меняя pubspec.
    $versionArguments = @()
    if ($BuildName) {
        $versionArguments += @('--build-name', $BuildName)
    }
    if ($BuildNumber) {
        $versionArguments += @('--build-number', $BuildNumber)
    }

    if ($buildAndroid) {
        $apkSourceDir = Join-PathParts -Base $appDir -Parts @('build', 'app', 'outputs', 'flutter-apk')

        # Очищаем APK прошлых сборок, чтобы в dist не попали чужие ABI и режимы.
        if (Test-Path $apkSourceDir) {
            Get-ChildItem -Path $apkSourceDir -Filter '*.apk' | Remove-Item -Force
        }

        $apkArguments = @('build', 'apk', "--$mode")
        $apkArguments += $versionArguments

        # На этой машине Gradle падает на инкрементальном Kotlin-кеше
        # (см. README, «Решение проблем»); собираем без него.
        $apkArguments += @('-P', 'kotlin.incremental=false')

        if ($SplitPerAbi) {
            if ($mode -eq 'release') {
                $apkArguments += '--split-per-abi'
            }
            else {
                Write-Warning '-SplitPerAbi действует только для release; для debug собирается один APK на все ABI.'
            }
        }

        Invoke-Flutter -FlutterArguments $apkArguments

        $apkDistDir = Join-Path $distDir 'android'
        if (Test-Path $apkDistDir) {
            Remove-Item $apkDistDir -Recurse -Force
        }
        New-Item -ItemType Directory -Force -Path $apkDistDir | Out-Null

        $apks = @(Get-ChildItem -Path $apkSourceDir -Filter '*.apk')
        if ($apks.Count -eq 0) {
            throw "После сборки не найдено ни одного APK в $apkSourceDir"
        }

        foreach ($apk in $apks) {
            # app-debug.apk -> work_rest_time_balancer-debug.apk
            $name = $apk.Name -replace '^app-', 'work_rest_time_balancer-'
            Copy-Item -Path $apk.FullName -Destination (Join-Path $apkDistDir $name) -Force
        }
    }

    if ($buildWindows) {
        $windowsArguments = @('build', 'windows', "--$mode")
        $windowsArguments += $versionArguments

        Invoke-Flutter -FlutterArguments $windowsArguments

        $configuration = if ($mode -eq 'debug') { 'Debug' } else { 'Release' }
        $windowsSourceDir = Join-PathParts -Base $appDir -Parts @('build', 'windows', 'x64', 'runner', $configuration)
        $windowsDistDir = Join-PathParts -Base $distDir -Parts @('windows', 'work_rest_time_balancer')

        Copy-BuildOutput -Source $windowsSourceDir -Destination $windowsDistDir
    }

    if ($buildLinux) {
        $linuxArguments = @('build', 'linux', "--$mode")
        $linuxArguments += $versionArguments

        Invoke-Flutter -FlutterArguments $linuxArguments

        $linuxSourceDir = Join-PathParts -Base $appDir -Parts @('build', 'linux', 'x64', $mode, 'bundle')
        $linuxDistRoot = Join-Path $distDir 'linux'
        if (Test-Path $linuxDistRoot) {
            Remove-Item $linuxDistRoot -Recurse -Force
        }

        $linuxDistDir = Join-PathParts -Base $distDir -Parts @('linux', 'work_rest_time_balancer')
        Copy-BuildOutput -Source $linuxSourceDir -Destination $linuxDistDir

        # Бит исполняемости главного файла bundle нужен для запуска и для tar.gz.
        $linuxBinary = Join-Path $linuxDistDir 'work_rest_time_balancer'
        if (-not (Test-Path $linuxBinary)) {
            throw "В Linux-сборке не найден исполняемый файл: $linuxBinary"
        }
        & chmod '+x' $linuxBinary
        if ($LASTEXITCODE -ne 0) {
            throw "chmod +x завершился с кодом $LASTEXITCODE для $linuxBinary"
        }
    }
}
finally {
    Pop-Location
}

Write-Host ''
Write-Host 'Готово:' -ForegroundColor Green

if ($buildAndroid) {
    Get-ChildItem -Path (Join-Path $distDir 'android') -Filter '*.apk' |
        ForEach-Object { Write-Host "  $($_.FullName)" }
}

if ($buildWindows) {
    Write-Host "  $(Join-PathParts -Base $distDir -Parts @('windows', 'work_rest_time_balancer'))"
}

if ($buildLinux) {
    Write-Host "  $(Join-PathParts -Base $distDir -Parts @('linux', 'work_rest_time_balancer'))"
}
