#! /usr/bin/pwsh
#Requires -Version 7.4
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipHelp,
    [switch]$SkipTests,
    [Switch]$BuildAndTestOnly,
    [string] $Task
)

$ErrorActionPreference = 'Stop'
# Helper function to get paths
$buildparams = @{
    Configuration = $Configuration
    SkipHelp      = $SkipHelp.IsPresent
    SkipTests     = $SkipTests.IsPresent
    File          = Join-Path $PSScriptRoot 'TerminalSessions.build.ps1'
    Task          = 'All'
}
pwsh.exe -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot '.github/Initialize-Build.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "Build dependency restore failed with exit code $LASTEXITCODE."
}
$modulePath = Join-Path $PSScriptRoot '.tools/Modules'
$env:PSModulePath = $modulePath + [IO.Path]::PathSeparator + $env:PSModulePath
Import-Module -Name InvokeBuild -MinimumVersion 5.14.23

if ($task) {
    $buildparams.Task = $task
}
elseif ($BuildAndTestOnly) {
    $buildparams.Task = 'BuildAndTest'
}

if (-Not $env:CI) {
    # this is just so the dll doesn't get locked on and i can rebuild without restarting terminal
    $sb = {
        param($bp)
        $ErrorActionPreference = 'Stop'
        Import-Module -Name InvokeBuild -MinimumVersion 5.14.23
        Invoke-Build @bp
    }
    pwsh.exe -NoProfile -Command $sb -args $buildparams
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }
}
else {
    Invoke-Build @buildparams
}
