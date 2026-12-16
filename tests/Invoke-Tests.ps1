#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$ResultPath = (Join-Path $PSScriptRoot '../artifacts/test-results/pester.xml'),

    [string]$PesterManifest = 'Pester'
)

$ErrorActionPreference = 'Stop'
$modulePath = Join-Path $PSScriptRoot '../.tools/Modules'
$env:PSModulePath = $modulePath + [IO.Path]::PathSeparator + $env:PSModulePath
Import-Module -Name $PesterManifest -MinimumVersion 6.3.0

$ResultPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ResultPath)
$null = New-Item -Path (Split-Path -Path $ResultPath -Parent) -ItemType Directory -Force
$config = New-PesterConfiguration
$config.Run.Path = $PSScriptRoot
$config.Run.PassThru = $true
$config.TestResult.Enabled = $true
$config.TestResult.OutputFormat = 'JUnitXml'
$config.TestResult.OutputPath = $ResultPath

$result = Invoke-Pester -Configuration $config
if ($result.PassedCount -eq 0 -or $result.Result -ne 'Passed') {
    throw "Pester did not pass. See '$ResultPath'."
}
