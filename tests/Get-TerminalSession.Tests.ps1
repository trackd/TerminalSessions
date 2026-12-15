BeforeAll {
    $projectRoot = Split-Path -Path $PSScriptRoot -Parent
    $outputPath = Join-Path -Path $projectRoot -ChildPath 'output'
    $moduleManifest = Join-Path -Path $outputPath -ChildPath 'TerminalSessions.psd1'
    if (-not (Test-Path $moduleManifest)) {
        # Attempt build if missing
        $buildScript = Join-Path -Path $projectRoot -ChildPath 'build.ps1'
        pwsh.exe -NoProfile -File $buildScript -Configuration Debug -SkipHelp -SkipTests | Out-Null
    }
    Import-Module -Name $moduleManifest -Force -ErrorAction Stop
    $localSessions = @(Get-TerminalSession -ErrorAction Stop)
}

Describe 'Get-TerminalSession basic enumeration' {
    It 'queries the local WTS server even when it has no user sessions' {
        { Get-TerminalSession -ErrorAction Stop } | Should -Not -Throw
    }

    It 'Returns at least one active or disconnected session on local host' {
        if ($localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }
        $sessions = Get-TerminalSession
        $sessions | Should -Not -BeNullOrEmpty
        ($sessions | Where-Object { $_.State -in 'Active', 'Disconnected' }).Count | Should -BeGreaterThan 0
    }

    It 'returns detailed sessions with <Case>' -TestCases @(
        @{ Case = 'no switch'; Options = @{} }
        @{ Case = '-Detailed'; Options = @{ Detailed = $true } }
        @{ Case = '-Detailed:$false'; Options = @{ Detailed = $false } }
        @{ Case = '-Details'; Options = @{ Details = $true } }
    ) {
        param($Options)

        if ($localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }

        $session = Get-TerminalSession @Options -ErrorAction Stop | Select-Object -First 1
        $session | Should -BeOfType ([TerminalSessions.SessionInfoExtra])
    }

    It 'returns basic session objects with -Simple' {
        if ($localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }

        $state = $localSessions[0].State
        $session = Get-TerminalSession -Simple -Detailed -State $state -ErrorAction Stop | Select-Object -First 1
        $session | Should -BeOfType ([TerminalSessions.SessionInfo])
        $session.State | Should -Be $state
        $session.PSObject.Properties['IdleTime'] | Should -BeNullOrEmpty
        $session.PSObject.Properties['LogonTime'] | Should -BeNullOrEmpty
    }

    It 'Pipeline stop with Select-Object -First does not error' {
        if ($localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }
        $result = Get-TerminalSession | Select-Object -First 1
        $result | Should -Not -BeNullOrEmpty
    }
}


Describe 'Get-TerminalSession vs quser comparison (if quser available)' {
    BeforeAll {
        $QUserSessions = @()
        if ($localSessions.Count -eq 0) {
            return
        }

        $quserRaw = & {
            $ErrorActionPreference = 'Continue'
            $PSNativeCommandUseErrorActionPreference = $false
            quser.exe 2>$null
        }
        $lines = $quserRaw | Where-Object { $_ -and ($_ -notmatch 'USERNAME') }
        $pattern = '^(?>\s*)(?<Leader>>)?(?<User>\S+)\s+(?:(?<Session>\S+)\s+)?(?<Id>\d+)\s+(?<State>\S+)\s+(?<Idle>\S+)\s+(?<Date>\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{4})\s+(?<Time>\d{1,2}:\d{2}(?:\s?[AP]M)?)'
        $QUserSessions = foreach ($line in $lines) {
            $m = [regex]::Match($line, $pattern)
            if (-not $m.Success) { continue }
            $idleRaw = $m.Groups['Idle'].Value
            $idleTs = [TimeSpan]::Zero
            if ($idleRaw -in @('none', '.', 'Disc')) { }
            elseif ($idleRaw -match '^(\d+)\+(\d+):(\d+)$') {
                $idleTs = ([TimeSpan]::FromDays([int]$matches[1]) + [TimeSpan]::FromHours([int]$matches[2]) + [TimeSpan]::FromMinutes([int]$matches[3]))
            }
            elseif ($idleRaw -match '^(\d+):(\d+)$') {
                $idleTs = New-TimeSpan -Hours $matches[1] -Minutes $matches[2]
            }
            elseif ($idleRaw -match '^(\d+)$') {
                $idleTs = New-TimeSpan -Minutes $matches[1]
            }
            $dateString = $m.Groups['Date'].Value + ' ' + $m.Groups['Time'].Value
            $logon = $null
            try { $logon = Get-Date -Date $dateString } catch { $logon = $null }
            [pscustomobject]@{
                UserName    = $m.Groups['User'].Value.TrimStart('>')
                SessionName = $m.Groups['Session'].Value
                SessionId   = [uint32]$m.Groups['Id'].Value
                State       = $m.Groups['State'].Value
                IdleTime    = $idleTs
                LogonTime   = $logon
            }
        }
    }

    It 'Parses quser output if available' {
        if (@($QUserSessions).Count -eq 0) {
            Set-ItResult -Skipped -Because 'No comparable quser output is available'
            return
        }
        $QUserSessions | Should -Not -BeNullOrEmpty
        @($QUserSessions | Where-Object LogonTime).Count | Should -BeGreaterThan 0
    }

    It 'Matches at least one username between quser and Get-TerminalSession' {
        if (@($QUserSessions).Count -eq 0) {
            Set-ItResult -Skipped -Because 'No comparable quser output is available'
            return
        }
        $sessions = Get-TerminalSession
        $quserUsers = $QUserSessions.UserName | Where-Object { $_ -and $_ -ne '>' }
        ($sessions.UserName | Where-Object { $_ -in $quserUsers }).Count | Should -BeGreaterThan 0
    }

    It 'LogonTime difference between quser and -Detailed output is within tolerance' {
        if (@($QUserSessions).Count -eq 0) {
            Set-ItResult -Skipped -Because 'No comparable quser output is available'
            return
        }
        $detailed = Get-TerminalSession -Detailed
        $byId = $detailed | Group-Object SessionId -AsHashTable
        $matchesval = 0
        foreach ($q in $QUserSessions) {
            if (-not $q.LogonTime) { continue }
            $s = $null
            if ($byId.ContainsKey($q.SessionId)) {
                $s = $byId[$q.SessionId]
            }
            if ($s -and $s.LogonTime) {
                $delta = [math]::Abs((($s.LogonTime) - ($q.LogonTime)).TotalMinutes)
                # Allow up to 5 minutes discrepancy (timezone / rounding / enumeration delays)
                $delta | Should -BeLessThan 5
                $matchesval++
            }
        }
        $matchesval | Should -BeGreaterThan 0
    }

    It 'IdleTime difference between quser and -Detailed output is within tolerance' {
        if (@($QUserSessions).Count -eq 0) {
            Set-ItResult -Skipped -Because 'No comparable quser output is available'
            return
        }
        $detailed = Get-TerminalSession -Detailed
        $byId = $detailed | Group-Object SessionId -AsHashTable
        $idleComparisons = 0
        foreach ($q in $QUserSessions) {
            # Match by SessionId from hash table or fallback to UserName search
            if ($byId.ContainsKey($q.SessionId)) {
                $s = $byId[$q.SessionId]
                # Treat null IdleTime as zero to allow comparison for active sessions
                $moduleIdle = if ($s.IdleTime) { $s.IdleTime } else { [TimeSpan]::Zero }
                $qIdle = if ($q.IdleTime) { $q.IdleTime } else { [TimeSpan]::Zero }
                $deltaMinutes = [math]::Abs(($moduleIdle - $qIdle).TotalMinutes)
                # Allow 5 minute discrepancy for long disconnected sessions (WTS resolution + sampling drift)
                $deltaMinutes | Should -BeLessThan 5
                $idleComparisons++
            }
        }
        $idleComparisons | Should -BeGreaterThan 0
    }
}

Describe 'Get-TerminalInfo and Get-TerminalClientInfo integration' {
    It 'Get-TerminalInfo returns objects with expected properties' {
        if ($localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }
        $info = Get-TerminalSession | Select-Object -First 1 | Get-TerminalInfo
        $info | Should -Not -BeNullOrEmpty
        $info.PSObject.Properties.Name | Should -Contain 'SessionId'
        $info.PSObject.Properties.Name | Should -Contain 'State'
    }

    It 'Get-TerminalClientInfo returns client details when client name present' {
        $withClient = Get-TerminalSession | Where-Object { $_.ClientName } | Select-Object -First 1
        if ($withClient) {
            $client = $withClient | Get-TerminalClientInfo
            $client | Should -Not -BeNullOrEmpty
            $client.PSObject.Properties.Name | Should -Contain 'ClientName'
            $client.PSObject.Properties.Name | Should -Contain 'EncryptionLevel'
        }
        else {
            Set-ItResult -Skipped -Because 'No remote client sessions available to test client info'
        }
    }
}

Describe 'Session action confirmation' {
    It '<Command> honors -WhatIf even with -Force' -TestCases @(
        @{ Command = 'Disconnect-TerminalSession' }
        @{ Command = 'Remove-TerminalSession' }
    ) {
        param($Command)

        # An invalid server and unassigned session give no live target.
        $result = & $Command -ComputerName ':' -SessionId 2147483646 -Force -WhatIf -ErrorAction Stop
        $result | Should -BeNullOrEmpty
    }

    It '<Command> honors the WhatIf preference even with -Force' -TestCases @(
        @{ Command = 'Disconnect-TerminalSession' }
        @{ Command = 'Remove-TerminalSession' }
    ) {
        param($Command)

        $WhatIfPreference = $true
        $result = & $Command -ComputerName ':' -SessionId 2147483646 -Force -ErrorAction Stop
        $result | Should -BeNullOrEmpty
    }
}

Describe 'Send-TerminalMessage failure results' {
    It 'rejects response waits outside the supported range' -TestCases @(
        @{ Timeout = 0 }
        @{ Timeout = 301 }
    ) {
        param($Timeout)

        { Send-TerminalMessage ':' 2147483646 'Test title' 'Test body' -TimeoutSeconds $Timeout -ErrorAction Stop } |
            Should -Throw -ExceptionType ([System.Management.Automation.ParameterBindingException])
    }
    It 'binds manual positional arguments and returns a failure for the requested recipient' {
        $result = Send-TerminalMessage ':' 2147483646 'Test title' 'Test body' -ErrorAction Stop

        $result | Should -BeOfType ([TerminalSessions.SendMessageResult])
        $result.ComputerName | Should -Be ':'
        $result.SessionId | Should -Be 2147483646
        $result.Success | Should -BeFalse
        $result.Response | Should -BeNullOrEmpty
        $result.Error | Should -Not -BeNullOrEmpty
        $result.NativeErrorCode | Should -Not -Be 0
    }

    It 'returns one failure per pipeline recipient when a server cannot be opened' {
        $targets = @(
            [pscustomobject]@{ ComputerName = ':'; SessionId = 2147483646 }
            [pscustomobject]@{ ComputerName = ':'; SessionId = 2147483645 }
        )
        $results = @($targets | Send-TerminalMessage -Title 'Test title' -Body 'Test body' -ErrorAction Stop)

        $results.Count | Should -Be 2
        $results.SessionId | Should -Contain 2147483646
        $results.SessionId | Should -Contain 2147483645
        $results.Success | Should -Not -Contain $true
    }
}

Describe 'Session filters and native client addresses' {
    It 'applies the state and online filters together' {
        if ($localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }
        $state = (Get-TerminalSession | Select-Object -First 1).State
        $matches = @(Get-TerminalSession -State $state)
        $matches | Should -Not -BeNullOrEmpty
        $matches | Where-Object State -ne $state | Should -BeNullOrEmpty
        Get-TerminalSession -State Disconnected -OnlineOnly | Should -BeNullOrEmpty
    }

    It 'decodes the UTF-16 IPv4 field and stops at its terminator' {
        $helper = [TerminalSessions.WtsNative].Assembly.GetType('TerminalSessions.Native.WtsHelpers', $true)
        $convert = $helper.GetMethod('ConvertToIPAddress', [System.Reflection.BindingFlags]'Static, NonPublic')
        $rawAddress = [uint16[]][char[]]"192.0.2.15`0ignored"
        $address = $convert.Invoke($null, @($rawAddress, [System.Net.Sockets.AddressFamily]::InterNetwork))
        $address.ToString() | Should -Be '192.0.2.15'
    }
}
