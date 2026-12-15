#! /usr/bin/pwsh
#Requires -Version 5.1 -Module InvokeBuild
param(
    [string]$Configuration = 'Release',
    [switch]$SkipHelp,
    [switch]$SkipTests
)
Write-Host "$($PSBoundParameters.GetEnumerator())" -ForegroundColor Cyan

$script:folders = @{
        ProjectRoot      = $PSScriptRoot
        SourcePath       = Join-Path $PSScriptRoot 'src'
        OutputPath       = Join-Path $PSScriptRoot 'output'
        ModuleSourcePath = Join-Path $PSScriptRoot 'module'
        DocsPath         = Join-Path $PSScriptRoot 'docs' 'en-US'
        TestPath         = Join-Path $PSScriptRoot 'tests'
        CsprojPath       = Join-Path $PSScriptRoot 'src' 'TerminalSessions.csproj'
        WorkerProject    = Join-Path $PSScriptRoot 'worker' 'TerminalSessions.MessageWorker.csproj'
        WorkerPath       = Join-Path $PSScriptRoot 'worker' 'bin' $Configuration 'net472' 'TerminalSessions.MessageWorker.exe'
        BinPath          = Join-Path $PSScriptRoot 'src' 'bin' $Configuration 'netstandard2.0'
}

task Clean {
    if (Test-Path -LiteralPath $folders.OutputPath) {
        $resolvedOutput = Get-Item -LiteralPath $folders.OutputPath -Force
        if (($resolvedOutput.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $resolvedOutput.FullName -ine [IO.Path]::Combine($PSScriptRoot, 'output')) {
            throw "Refusing to clean unexpected output path '$($resolvedOutput.FullName)'."
        }
        Remove-Item -LiteralPath $folders.OutputPath -Recurse -Force
    }
    New-Item -Path $folders.OutputPath -ItemType Directory -Force | Out-Null
}

task Build {
    if (-not (Test-Path $folders.CsprojPath)) {
        Write-Warning 'C# project not found, skipping Build'
        return
    }
    Push-Location $folders.SourcePath
    try {
        $moduleManifest = Import-PowerShellDataFile -LiteralPath (Join-Path $folders.ModuleSourcePath 'TerminalSessions.psd1')
        foreach ($project in @($folders.CsprojPath, $folders.WorkerProject)) {
            $buildOutput = dotnet build $project --configuration $Configuration --nologo --verbosity minimal "-p:Version=$($moduleManifest.ModuleVersion)" 2>&1
            if ($LASTEXITCODE -ne 0) {
                throw "Build failed:`n$buildOutput"
            }
        }
    }
    finally {
        Pop-Location
    }
}

task CopyArtifacts {
    if (-not (Test-Path $folders.BinPath)) {
        Write-Warning 'Binary output path not found, skipping CopyArtifacts'
        return
    }

    $dllPath = Join-Path $folders.BinPath 'TerminalSessions.dll'
    if (-not (Test-Path $dllPath)) {
        throw "DLL not found at: $dllPath"
    }
    Copy-Item -LiteralPath $dllPath, $folders.WorkerPath -Destination $folders.OutputPath -Force -ErrorAction Stop

    # Copy PDB in Debug configuration
    if ($Configuration -eq 'Debug') {
        $pdbPath = Join-Path $folders.BinPath 'TerminalSessions.pdb'
        if (Test-Path $pdbPath) {
            Copy-Item -Path $pdbPath -Destination $folders.OutputPath -Force
        }
    }
}

task ModuleFiles {
    if (Test-Path $folders.ModuleSourcePath) {
        Get-ChildItem -Path $folders.ModuleSourcePath -File | ForEach-Object {
            Copy-Item -Path $_.FullName -Destination $folders.OutputPath -Force
        }
    }
    else {
        Write-Warning "Module directory not found at: $($folders.ModuleSourcePath)"
    }
    $moduleName = 'TerminalSessions'
    $testModuleManifestSplat = @{
        # ErrorAction   = 'Ignore'
        # WarningAction = 'Ignore'
        Path = Join-Path $folders.OutputPath "$moduleName.psd1"
    }
    $manifest = Test-ModuleManifest @testModuleManifestSplat
}

task GenerateHelp -if (-not $SkipHelp) {
    if (-not (Test-Path -LiteralPath $folders.DocsPath)) {
        throw "Documentation path not found at: $($folders.DocsPath)"
    }
    Import-Module -Name Microsoft.PowerShell.PlatyPS -RequiredVersion 1.0.1 -ErrorAction Stop

    $modulePath = Join-Path $folders.OutputPath 'TerminalSessions.psd1'
    if (-not (Test-Path $modulePath)) {
        throw "Module manifest not found at: $modulePath"
    }

    Import-Module $modulePath -Force

    $helpOutputPath = Join-Path $folders.OutputPath 'en-US'
    New-Item -Path $helpOutputPath -ItemType Directory -Force | Out-Null

    $allCommandHelp = Get-ChildItem -Path $folders.DocsPath -Filter '*.md' -Recurse -File |
        Where-Object { $_.Name -ne 'TerminalSessions.md' } |
        Import-MarkdownCommandHelp

    if ($allCommandHelp.Count -eq 0) {
        throw 'No authored cmdlet help was found.'
    }

    $tempOutputPath = Join-Path $folders.ProjectRoot 'artifacts' 'help'
    Export-MamlCommandHelp -CommandHelp $allCommandHelp -OutputFolder $tempOutputPath -Force -ErrorAction Stop | Out-Null
    $generatedFile = Get-ChildItem -LiteralPath $tempOutputPath -Filter 'TerminalSessions.dll-Help.xml' -Recurse -File |
        Select-Object -First 1
    if (-not $generatedFile) {
        throw 'The help generator did not produce TerminalSessions.dll-Help.xml.'
    }
    Move-Item -LiteralPath $generatedFile.FullName -Destination $helpOutputPath -Force
}

task Test -if (-not $SkipTests) {
    & (Join-Path $folders.TestPath 'Invoke-Tests.ps1')
}

task Package {
    $helpFile = Join-Path $folders.OutputPath 'en-US' 'TerminalSessions.dll-Help.xml'
    if (-not (Test-Path -LiteralPath $helpFile -PathType Leaf)) {
        throw 'Build TerminalSessions with generated help before packaging it.'
    }
    $worker = Join-Path $folders.OutputPath 'TerminalSessions.MessageWorker.exe'
    if (-not (Test-Path -LiteralPath $worker -PathType Leaf)) {
        throw 'Build TerminalSessions with its message worker before packaging it.'
    }
    Import-Module -Name Microsoft.PowerShell.PSResourceGet -RequiredVersion 1.3.1 -ErrorAction Stop
    $packagePath = Join-Path $PSScriptRoot 'artifacts' 'package'
    $null = New-Item -Path $packagePath -ItemType Directory -Force
    Compress-PSResource -Path $folders.OutputPath -DestinationPath $packagePath -ErrorAction Stop
}

task All -Jobs Clean, Build, CopyArtifacts, ModuleFiles, GenerateHelp, Test
task BuildAndTest -Jobs Clean, Build, CopyArtifacts, ModuleFiles, Test
