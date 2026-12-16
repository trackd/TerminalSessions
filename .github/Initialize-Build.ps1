#Requires -Version 7.4
[CmdletBinding()]
param(
    [switch]$PublishOnly
)

$ErrorActionPreference = 'Stop'
$modulePath = Join-Path $PSScriptRoot '../.tools/Modules'
$env:PSModulePath = $modulePath + [IO.Path]::PathSeparator + $env:PSModulePath
$tools = @{
    'Microsoft.PowerShell.PSResourceGet' = '1.3.1'
}
if (-not $PublishOnly.IsPresent) {
    $tools['InvokeBuild'] = '5.14.23'
    $tools['Microsoft.PowerShell.PlatyPS'] = '1.0.4'
    $tools['Pester'] = '6.3.0'
}

Import-Module -Name Microsoft.PowerShell.PSResourceGet
$mirrorUri = [uri]'https://pwsh.gallery/index.json'
$mirror = Get-PSResourceRepository -Name pwsh.gallery -ErrorAction SilentlyContinue
if (-not $mirror) {
    Register-PSResourceRepository -Name pwsh.gallery -Uri $mirrorUri -Priority 1 -Trusted
}
elseif ($mirror.Uri -ne $mirrorUri) {
    throw "The pwsh.gallery repository must use $mirrorUri."
}
elseif ($mirror.Priority -ne 1 -or -not $mirror.Trusted) {
    Set-PSResourceRepository -Name pwsh.gallery -Priority 1 -Trusted
}

if (-not (Get-PSResourceRepository -Name PSGallery -ErrorAction SilentlyContinue)) {
    Register-PSResourceRepository -PSGallery -Priority 50
}

foreach ($tool in $tools.GetEnumerator()) {
    $specification = @{ ModuleName = $tool.Key; ModuleVersion = $tool.Value }
    if (Get-Module -ListAvailable -FullyQualifiedName $specification |
            Where-Object { -not $_.PrivateData.PSData.Prerelease }) {
        continue
    }

    $null = New-Item -Path $modulePath -ItemType Directory -Force
    $save = @{
        Name = $tool.Key
        Version = "[$($tool.Value),)"
        Path = $modulePath
        TrustRepository = $true
        Quiet = $true
    }
    try {
        Save-PSResource @save -Repository pwsh.gallery
    }
    catch {
        Write-Verbose "Could not restore $($tool.Key) from pwsh.gallery. Trying PSGallery."
        Save-PSResource @save -Repository PSGallery
    }
}
