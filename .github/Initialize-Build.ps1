#Requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$PublishOnly
)

$ErrorActionPreference = 'Stop'
$tools = @{
    'Microsoft.PowerShell.PSResourceGet' = '1.3.1'
}
if (-not $PublishOnly.IsPresent) {
    $tools['InvokeBuild'] = '5.14.23'
    $tools['Microsoft.PowerShell.PlatyPS'] = '1.0.1'
    $tools['Pester'] = '5.7.1'
}

foreach ($name in $tools.Keys) {
    $version = $tools[$name]
    if (-not (Get-Module -ListAvailable -FullyQualifiedName @{ ModuleName = $name; RequiredVersion = $version })) {
        Install-PSResource -Name $name -Version $version -Repository PSGallery -Scope CurrentUser -TrustRepository
    }
}
