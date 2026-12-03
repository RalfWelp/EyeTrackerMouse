#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Analyze calibration test results from JSON logs
.DESCRIPTION
    This script loads all test results from the CalibrationTests directory
    and generates comparison reports
.EXAMPLE
    .\analyze_tests.ps1
    # Shows all available tests and generates comparison reports
#>

param(
    [string]$Action = "summary"
)

$testDir = Join-Path (Split-Path $PSScriptRoot -Parent) "CalibrationTests"

if (-not (Test-Path $testDir)) {
    Write-Host "No CalibrationTests directory found at: $testDir" -ForegroundColor Red
    Write-Host "Run some calibration tests first to generate log files." -ForegroundColor Yellow
    exit 1
}

$testFiles = Get-ChildItem -Path $testDir -Filter "test_*.json" | Sort-Object LastWriteTime -Descending

if ($testFiles.Count -eq 0) {
    Write-Host "No test log files found in $testDir" -ForegroundColor Red
    exit 1
}

Write-Host "`n╔════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan
Write-Host "║   CALIBRATION TEST ANALYSIS                              ║" -ForegroundColor Cyan
Write-Host "╚════════════════════════════════════════════════════════════╝`n" -ForegroundColor Cyan

Write-Host "Found $($testFiles.Count) test log file(s):`n" -ForegroundColor Green

$tests = @()
$testFiles | ForEach-Object {
    $json = Get-Content $_.FullName | ConvertFrom-Json
    $tests += $json
    $config = $json.configuration
    $timestamp = $json.timestamp
    $samples = $json.totalSamples
    $overallError = ($json.results | Measure-Object -Property meanError -Average).Average
    
    Write-Host "  ✓ $($_.Name)" -ForegroundColor Green
    Write-Host "    Config: $config"
    Write-Host "    Time: $timestamp"
    Write-Host "    Samples: $samples | Mean Error: $([math]::Round($overallError, 2))px`n"
}

if ($tests.Count -gt 1) {
    Write-Host "`n╔════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan
    Write-Host "║   COMPARISON RESULTS                                       ║" -ForegroundColor Cyan
    Write-Host "╚════════════════════════════════════════════════════════════╝`n" -ForegroundColor Cyan

    Write-Host "CONFIGURATION RANKING (by accuracy):`n" -ForegroundColor Yellow
    
    $ranked = $tests | ForEach-Object {
        $overallError = ($_.results | Measure-Object -Property meanError -Average).Average
        [PSCustomObject]@{
            Config = $_.configuration
            MeanError = $overallError
            Timestamp = $_.timestamp
            Samples = $_.totalSamples
        }
    } | Sort-Object MeanError
    
    $ranked | ForEach-Object {
        $rank = $ranked.IndexOf($_) + 1
        $emoji = if ($_.MeanError -lt 25) { "✓" } elseif ($_.MeanError -lt 50) { "⚠" } else { "✗" }
        $color = if ($_.MeanError -lt 25) { "Green" } elseif ($_.MeanError -lt 50) { "Yellow" } else { "Red" }
        
        Write-Host "$rank. $($_.Config)" -ForegroundColor $color
        Write-Host "   Mean Error: $([math]::Round($_.MeanError, 2))px | Samples: $($_.Samples)" -ForegroundColor $color
    }
    
    Write-Host "`n"
    
    # Show best vs worst improvement
    $best = $ranked[0]
    $worst = $ranked[-1]
    $improvement = (($worst.MeanError - $best.MeanError) / $worst.MeanError) * 100
    
    Write-Host "IMPROVEMENT ANALYSIS:" -ForegroundColor Cyan
    Write-Host "  Best:  $($best.Config) - $([math]::Round($best.MeanError, 2))px"
    Write-Host "  Worst: $($worst.Config) - $([math]::Round($worst.MeanError, 2))px"
    Write-Host "  Improvement: $([math]::Round($improvement, 1))%`n"
}

Write-Host "RECOMMENDATION:" -ForegroundColor Cyan

$bestError = ($tests | ForEach-Object { ($_.results | Measure-Object -Property meanError -Average).Average } | Measure-Object -Minimum).Minimum

if ($bestError -lt 25) {
    Write-Host "✓ Accuracy is EXCELLENT (< 25px)" -ForegroundColor Green
} elseif ($bestError -lt 50) {
    Write-Host "⚠ Accuracy is GOOD (25-50px)" -ForegroundColor Yellow
    Write-Host "  Consider enabling 3D Gaze Vector filter"
} else {
    Write-Host "✗ Accuracy needs improvement (> 50px)" -ForegroundColor Red
    Write-Host "  Recalibrate Beam tracker and test in better lighting"
}

Write-Host "`nTest logs saved in: $testDir`n" -ForegroundColor Gray

# Export CSV for spreadsheet analysis
$csvFile = Join-Path $testDir "comparison_$(Get-Date -Format yyyyMMdd_HHmmss).csv"
$csv = "Timestamp,Configuration,Point,Repetition,MeanError,StdDev,Samples`n"

$tests | ForEach-Object {
    $test = $_
    $_.results | ForEach-Object {
        $csv += "$($test.timestamp),$($test.configuration),$($_.point),$($_.repetition),$($_.meanError),$($_.stdDevError),$($_.sampleCount)`n"
    }
}

$csv | Out-File -FilePath $csvFile -Encoding UTF8
Write-Host "Exported comparison data to: $(Split-Path $csvFile -Leaf)" -ForegroundColor Green
