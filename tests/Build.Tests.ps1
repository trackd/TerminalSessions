Describe 'Build and release review regressions' {
    BeforeAll {
        $projectRoot = Split-Path -Path $PSScriptRoot -Parent
    }

    It 'updates the manifest relative to the PowerShell location' {
        $fixture = Join-Path -Path $TestDrive -ChildPath 'manifest'
        $null = New-Item -Path $fixture -ItemType Directory
        $manifest = Join-Path -Path $fixture -ChildPath 'example.psd1'
        Set-Content -LiteralPath $manifest -Value @('@{', "    ModuleVersion = '0.1.0'", '}')
        $env:TERMINALSESSIONS_VERSION_TEST_DIRECTORY = $fixture
        $env:TERMINALSESSIONS_VERSION_TEST_SCRIPT = Join-Path -Path $projectRoot -ChildPath '.github/Set-ModuleVersion.ps1'
        try {
            pwsh.exe -NoProfile -NonInteractive -Command {
                $ErrorActionPreference = 'Stop'
                Set-Location -LiteralPath $env:TERMINALSESSIONS_VERSION_TEST_DIRECTORY
                & $env:TERMINALSESSIONS_VERSION_TEST_SCRIPT -Version '0.2.0' -Path './example.psd1'
            }
            $LASTEXITCODE | Should -Be 0
            (Import-PowerShellDataFile -LiteralPath $manifest).ModuleVersion | Should -Be '0.2.0'
        }
        finally {
            Remove-Item -LiteralPath Env:TERMINALSESSIONS_VERSION_TEST_DIRECTORY,Env:TERMINALSESSIONS_VERSION_TEST_SCRIPT
        }
    }

    It 'reports task failures when CI is <Ci>' -TestCases @(
        @{ Ci = 'true' }
        @{ Ci = '' }
    ) {
        param($Ci)

        $fixture = Join-Path -Path $TestDrive -ChildPath 'build'
        $null = New-Item -Path $fixture -ItemType Directory -Force
        $fixtureGitHub = Join-Path -Path $fixture -ChildPath '.github'
        $null = New-Item -Path $fixtureGitHub -ItemType Directory -Force
        Copy-Item -LiteralPath (Join-Path $projectRoot 'build.ps1') -Destination $fixture
        Set-Content -LiteralPath (Join-Path $fixtureGitHub 'Initialize-Build.ps1') -Value '# Use the already restored InvokeBuild.'
        $tasks = @(
            'param($Configuration, [switch]$SkipHelp, [switch]$SkipTests)'
            "task FixtureFailure { throw 'Fixture task failed' }"
        )
        Set-Content -LiteralPath (Join-Path $fixture 'TerminalSessions.build.ps1') -Value $tasks
        $stderr = Join-Path -Path $fixture -ChildPath 'stderr.txt'
        $stdout = Join-Path -Path $fixture -ChildPath 'stdout.txt'
        $originalCi = $env:CI
        try {
            $env:CI = $Ci
            $buildScript = Join-Path $fixture 'build.ps1'
            $processOptions = @{
                FilePath = 'pwsh.exe'
                ArgumentList = '-NoProfile', '-NonInteractive', '-File', ('"{0}"' -f $buildScript), '-Task', 'FixtureFailure'
                RedirectStandardError = $stderr
                RedirectStandardOutput = $stdout
                WindowStyle = 'Hidden'
                Wait = $true
                PassThru = $true
            }
            $process = Start-Process @processOptions
            try {
                $process.ExitCode | Should -Not -Be 0
            }
            finally {
                $process.Dispose()
            }
            Get-Content -LiteralPath $stderr -Raw | Should -Match 'Fixture task failed'
        }
        finally {
            $env:CI = $originalCi
        }
    }
}
