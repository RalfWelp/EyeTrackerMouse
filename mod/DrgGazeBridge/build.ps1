# Builds DrgGazeBridge against RE-UE4SS and optionally installs it into DRG.
#
#   .\build.ps1             # configure (first run) and build
#   .\build.ps1 -Install    # build and copy to the game's UE4SS Mods folder
#
# Needs: Visual Studio 2022 Build Tools (C++), Rust (MSVC toolchain) and a
# RE-UE4SS clone in .\RE-UE4SS (see README.md, section "Build").
param(
    [switch]$Install,
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Deep Rock Galactic',
    [string]$Config = 'Game__Shipping__Win64'
)

# 'Continue', not 'Stop': Windows PowerShell 5.1 turns any stderr line of a
# native tool (cmake prints status there) into a terminating error. Native
# steps are checked via $LASTEXITCODE instead.
$ErrorActionPreference = 'Continue'
$root = $PSScriptRoot
$buildDir = Join-Path $root 'build'

if (-not (Test-Path (Join-Path $root 'RE-UE4SS\CMakeLists.txt'))) {
    throw "RE-UE4SS not found in $root\RE-UE4SS. See README.md, section 'Build'."
}

# UE4SS needs rustc/cargo; a shell opened before installing rustup lacks them.
$cargoBin = Join-Path $env:USERPROFILE '.cargo\bin'
if (-not (Get-Command rustc -ErrorAction SilentlyContinue) -and (Test-Path $cargoBin)) {
    $env:Path = "$cargoBin;$env:Path"
}

# Load the MSVC x64 environment (cl, link, cmake, ninja) into this session.
if (-not (Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'Visual Studio with the C++ tools was not found.' }
    $vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
    # vcvars itself calls vswhere and expects it on PATH.
    $env:Path = "$(Split-Path $vswhere);$env:Path"
    cmd /c "`"$vcvars`" >nul 2>nul && set" | ForEach-Object {
        if ($_ -match '^([^=]+)=(.*)$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] }
    }
}

if (-not (Test-Path (Join-Path $buildDir 'build.ninja'))) {
    cmake -S $root -B $buildDir -G Ninja "-DCMAKE_BUILD_TYPE=$Config"
    if ($LASTEXITCODE -ne 0) { throw 'CMake configure failed.' }
}

cmake --build $buildDir --target DrgGazeBridge
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$dll = Get-ChildItem -Path $buildDir -Recurse -Filter 'DrgGazeBridge.dll' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $dll) { throw 'DrgGazeBridge.dll not found after build.' }
Write-Host "Built: $($dll.FullName)"

if ($Install) {
    if (Get-Process -Name 'FSD-Win64-Shipping' -ErrorAction SilentlyContinue) {
        throw 'Deep Rock Galactic is running. Close it before installing.'
    }
    $mods = Join-Path $GameDir 'FSD\Binaries\Win64\ue4ss\Mods'
    $target = Join-Path $mods 'DrgGazeBridge\dlls'
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item $dll.FullName (Join-Path $target 'main.dll') -Force

    $modsTxt = Join-Path $mods 'mods.txt'
    $lines = Get-Content $modsTxt
    if (-not ($lines -match '^\s*DrgGazeBridge\s*:')) {
        # Insert before the built-in keybinds block, which must stay last.
        $idx = [Array]::FindIndex([string[]]$lines, [Predicate[string]]{ param($l) $l -match '^; Built-in keybinds' })
        if ($idx -lt 0) { $lines += 'DrgGazeBridge : 1' }
        else { $lines = $lines[0..($idx - 1)] + 'DrgGazeBridge : 1' + $lines[$idx..($lines.Count - 1)] }
        Set-Content -Path $modsTxt -Value $lines -Encoding ascii
    }
    Write-Host "Installed to $target\main.dll"
}
