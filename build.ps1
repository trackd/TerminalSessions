#! /usr/bin/pwsh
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
    Result        = 'Result'
    Safe          = $true
}
& (Join-Path $PSScriptRoot '.github/Initialize-Build.ps1')
Import-Module -Name InvokeBuild -RequiredVersion 5.14.23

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
        Import-Module -Name InvokeBuild -RequiredVersion 5.14.23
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
