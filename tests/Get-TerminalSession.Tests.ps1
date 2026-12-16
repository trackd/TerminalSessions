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
    It 'honors the verbose switch and preference' {
        $VerbosePreference = 'SilentlyContinue'
        $quietRecords = @(Get-TerminalSession -ErrorAction Stop 4>&1)
        $explicitRecords = @(Get-TerminalSession -Verbose -ErrorAction Stop 4>&1)

        $VerbosePreference = 'Continue'
        $inheritedRecords = @(Get-TerminalSession -ErrorAction Stop 4>&1)
        $suppressedRecords = @(Get-TerminalSession -Verbose:$false -ErrorAction Stop 4>&1)

        ($quietRecords | Where-Object { $_ -is [System.Management.Automation.VerboseRecord] }) | Should -BeNullOrEmpty
        ($explicitRecords | Where-Object { $_ -is [System.Management.Automation.VerboseRecord] }) | Should -Not -BeNullOrEmpty
        ($inheritedRecords | Where-Object { $_ -is [System.Management.Automation.VerboseRecord] }) | Should -Not -BeNullOrEmpty
        ($suppressedRecords | Where-Object { $_ -is [System.Management.Automation.VerboseRecord] }) | Should -BeNullOrEmpty
    }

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
        $session.ClientName | Should -BeNullOrEmpty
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

    It '<Command> still prompts when -Confirm is explicit with -Force' -TestCases @(
        @{ Command = 'Disconnect-TerminalSession' }
        @{ Command = 'Remove-TerminalSession' }
    ) {
        param($Command)

        # A hostless runspace cannot prompt, so asking for confirmation fails instead of acting.
        $shell = [powershell]::Create()
        try {
            $null = $shell.AddCommand('Import-Module').AddParameter('Name', $moduleManifest).AddStatement()
            $null = $shell.AddCommand($Command).AddParameter('ComputerName', ':').AddParameter('SessionId', [uint32]2147483646).
                AddParameter('Force').AddParameter('Confirm')
            $result = $shell.Invoke()
            $result | Should -BeNullOrEmpty
            $shell.Streams.Error.FullyQualifiedErrorId | Should -BeLike 'HostFunctionNotImplemented*'
        }
        finally {
            $shell.Dispose()
        }
    }
}

Describe 'Remote target parameters' {
    It '<Command> rejects -Credential with -Session' -TestCases @(
        @{ Command = 'Get-TerminalInfo' }
        @{ Command = 'Get-TerminalClientInfo' }
        @{ Command = 'Disconnect-TerminalSession' }
        @{ Command = 'Remove-TerminalSession' }
    ) {
        param($Command)

        $credential = [pscredential]::new('user', (ConvertTo-SecureString 'unused' -AsPlainText -Force))
        $session = New-MockObject -Type ([System.Management.Automation.Runspaces.PSSession])
        $force = if ($Command -like '*-TerminalSession') { @{ Force = $true } } else { @{} }
        { & $Command -SessionId 2147483646 -Credential $credential -Session $session @force -ErrorAction Stop } |
            Should -Throw '*either -Credential or -Session*'
    }

    It '<Command> requires -Credential for -ConfigurationName' -TestCases @(
        @{ Command = 'Get-TerminalInfo' }
        @{ Command = 'Disconnect-TerminalSession' }
    ) {
        param($Command)

        $force = if ($Command -like '*-TerminalSession') { @{ Force = $true } } else { @{} }
        { & $Command -SessionId 2147483646 -ConfigurationName 'Microsoft.PowerShell' @force -ErrorAction Stop } |
            Should -Throw '*ConfigurationName*'
    }
}

Describe 'WTS calls through a PowerShell session' {
    BeforeAll {
        $remote = $null
        if ($PSVersionTable.PSEdition -eq 'Core') {
            # A Windows PowerShell child process exercises the same transport without WinRM.
            $remote = New-PSSession -UseWindowsPowerShell -ErrorAction SilentlyContinue
        }
    }

    AfterAll {
        if ($remote) { Remove-PSSession -Session $remote }
    }

    It 'matches the direct session list' {
        if (-not $remote) {
            Set-ItResult -Skipped -Because 'Windows PowerShell sessions need PowerShell 7'
            return
        }

        $direct = @(Get-TerminalSession -Simple | Sort-Object SessionId)
        $viaSession = @(Get-TerminalSession -Session $remote -Simple -ErrorAction Stop | Sort-Object SessionId)
        $viaSession.SessionId | Should -Be $direct.SessionId
        $viaSession.UserName | Should -Be $direct.UserName
        if ($viaSession) {
            $viaSession[0] | Should -BeOfType ([TerminalSessions.SessionInfo])
            $viaSession[0].ComputerName | Should -Be $remote.ComputerName
        }
    }

    It 'returns typed details through the session' {
        if (-not $remote -or $localSessions.Count -eq 0) {
            Set-ItResult -Skipped -Because 'No Windows PowerShell session or interactive user session is available'
            return
        }

        $session = Get-TerminalSession -Session $remote -ErrorAction Stop | Select-Object -First 1
        $session | Should -BeOfType ([TerminalSessions.SessionInfoExtra])
        $session.State | Should -BeOfType ([TerminalSessions.WtsConnectState])

        $info = $session | Get-TerminalInfo -Session $remote -ErrorAction Stop
        $info | Should -BeOfType ([TerminalSessions.WTSInfo])
        $info.SessionId | Should -Be $session.SessionId
    }

    It 'reports per-session failures from the remote endpoint' {
        if (-not $remote) {
            Set-ItResult -Skipped -Because 'Windows PowerShell sessions need PowerShell 7'
            return
        }

        $result = Send-TerminalMessage -Session $remote -SessionId 2147483646 -Title 'Test title' -Body 'Test body' -ErrorAction Stop
        $result | Should -BeOfType ([TerminalSessions.SendMessageResult])
        $result.Success | Should -BeFalse
        $result.NativeErrorCode | Should -Not -Be 0
        $result.ComputerName | Should -Be $remote.ComputerName

        $failure = $null
        Get-TerminalInfo -Session $remote -SessionId 2147483646 -ErrorAction SilentlyContinue -ErrorVariable failure
        $failure | Should -Not -BeNullOrEmpty
        $failure[0].Exception | Should -BeOfType ([System.ComponentModel.Win32Exception])
    }

    It 'sends more recipients than one wave and returns a result for each' {
        if (-not $remote) {
            Set-ItResult -Skipped -Because 'Windows PowerShell sessions need PowerShell 7'
            return
        }

        # 17 recipients need two requests of at most 16.
        $recipients = 2147483630..2147483646 | ForEach-Object {
            [TerminalSessions.SessionInfo]@{ ComputerName = $remote.ComputerName; SessionId = [uint32]$_ }
        }
        $results = @($recipients | Send-TerminalMessage -Session $remote -Title 'Test title' -Body 'Test body' -ErrorAction Stop)
        $results.Count | Should -Be 17
        ($results.SessionId | Sort-Object) | Should -Be ($recipients.SessionId | Sort-Object)
        $results.Success | Should -Not -Contain $true
    }

    It 'refuses to act on another computer through the session' {
        if (-not $remote) {
            Set-ItResult -Skipped -Because 'Windows PowerShell sessions need PowerShell 7'
            return
        }

        $failure = $null
        Get-TerminalInfo -Session $remote -ComputerName 'other-host.invalid' -SessionId 1 -ErrorAction SilentlyContinue -ErrorVariable failure
        $failure | Should -Not -BeNullOrEmpty
        $failure[0].Exception | Should -BeOfType ([System.ArgumentException])
        $failure[0].Exception.Message | Should -BeLike '*other-host.invalid*'

        $other = [TerminalSessions.SessionInfo]@{ ComputerName = 'other-host.invalid'; SessionId = 1 }
        $result = $other | Send-TerminalMessage -Session $remote -Title 'Test title' -Body 'Test body' -ErrorAction Stop
        $result.Success | Should -BeFalse
        $result.Error | Should -BeLike '*other-host.invalid*'

        $other | Disconnect-TerminalSession -Session $remote -Force -ErrorAction SilentlyContinue -ErrorVariable failure
        $failure[0].Exception | Should -BeOfType ([System.ArgumentException])
    }}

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

    It 'decodes <Family> addresses from the WTS_CLIENT_ADDRESS bytes' -TestCases @(
        @{ Family = 'InterNetwork'; Expected = '192.0.2.15' }
        @{ Family = 'InterNetworkV6'; Expected = '2001:db8::15' }
    ) {
        param($Family, $Expected)

        $helper = [TerminalSessions.WtsNative].Assembly.GetType('TerminalSessions.Native.WtsHelpers', $true)
        $decode = $helper.GetMethod('DecodeClientAddress', [System.Reflection.BindingFlags]'Static, NonPublic')
        # The address starts two bytes into the 20-byte field.
        $field = [byte[]]::new(20)
        $bytes = ([System.Net.IPAddress]::Parse($Expected)).GetAddressBytes()
        [Array]::Copy($bytes, 0, $field, 2, $bytes.Length)
        $address = $decode.Invoke($null, @($field, [System.Net.Sockets.AddressFamily]$Family))
        $address.ToString() | Should -Be $Expected
    }

    It 'returns no address for other address families' {
        $helper = [TerminalSessions.WtsNative].Assembly.GetType('TerminalSessions.Native.WtsHelpers', $true)
        $decode = $helper.GetMethod('DecodeClientAddress', [System.Reflection.BindingFlags]'Static, NonPublic')
        $decode.Invoke($null, @([byte[]]::new(20), [System.Net.Sockets.AddressFamily]::Pup)) | Should -BeNullOrEmpty
    }

    It 'uses the offset at the current time, not at the logon date, like quser (<Case>)' -TestCases @(
        # Issue 1: in standard time, a logon from daylight saving time shifts by today's offset.
        @{ Case = 'CST now, logon in CDT'; Zone = 'Central Standard Time'; Now = '2025-12-12T18:00:00Z'; Logon = '2025-10-30T14:00:00Z'; Expected = '2025-10-30T08:00:00' }
        @{ Case = 'CDT now, logon in CST'; Zone = 'Central Standard Time'; Now = '2026-07-01T18:00:00Z'; Logon = '2026-01-15T14:00:00Z'; Expected = '2026-01-15T09:00:00' }
        @{ Case = 'CET now, logon in CEST'; Zone = 'W. Europe Standard Time'; Now = '2026-12-16T10:00:00Z'; Logon = '2026-07-01T12:00:00Z'; Expected = '2026-07-01T13:00:00' }
        @{ Case = 'CEST now, logon in CET'; Zone = 'W. Europe Standard Time'; Now = '2026-07-01T10:00:00Z'; Logon = '2026-01-15T12:00:00Z'; Expected = '2026-01-15T14:00:00' }
        @{ Case = 'same offset'; Zone = 'W. Europe Standard Time'; Now = '2026-12-16T10:00:00Z'; Logon = '2026-12-14T01:33:52Z'; Expected = '2026-12-14T02:33:52' }
        @{ Case = 'UTC'; Zone = 'UTC'; Now = '2026-07-01T10:00:00Z'; Logon = '2026-01-15T12:00:00Z'; Expected = '2026-01-15T12:00:00' }
    ) {
        param($Zone, $Now, $Logon, $Expected)

        $helper = [TerminalSessions.WtsNative].Assembly.GetType('TerminalSessions.Native.WtsHelpers', $true)
        $convert = $helper.GetMethod('ConvertFileTimeToLocal', [System.Reflection.BindingFlags]'Static, NonPublic', $null,
            [type[]]@([long], [System.TimeZoneInfo], [datetime]), $null)
        $culture = [cultureinfo]::InvariantCulture
        $utcStyle = [System.Globalization.DateTimeStyles]'AdjustToUniversal, AssumeUniversal'
        $nowUtc = [datetime]::Parse($Now, $culture, $utcStyle)
        $logonUtc = [datetime]::Parse($Logon, $culture, $utcStyle)
        $zoneInfo = [System.TimeZoneInfo]::FindSystemTimeZoneById($Zone)

        $local = $convert.Invoke($null, @($logonUtc.ToFileTimeUtc(), $zoneInfo, $nowUtc))
        $local.Kind | Should -Be ([System.DateTimeKind]::Local)
        $local.ToString('s', $culture) | Should -Be $Expected
    }

    It 'converts with the local zone and the current time by default' {
        $helper = [TerminalSessions.WtsNative].Assembly.GetType('TerminalSessions.Native.WtsHelpers', $true)
        $convert = $helper.GetMethod('ConvertFileTimeToLocal', [System.Reflection.BindingFlags]'Static, NonPublic', $null, [type[]]@([long]), $null)
        $logonUtc = [datetime]::new(2026, 7, 1, 12, 0, 0, [System.DateTimeKind]::Utc)
        $offset = [System.TimeZoneInfo]::Local.GetUtcOffset([datetime]::UtcNow)

        $local = $convert.Invoke($null, @($logonUtc.ToFileTimeUtc()))
        $local.Kind | Should -Be ([System.DateTimeKind]::Local)
        $local.Ticks | Should -Be ($logonUtc + $offset).Ticks
    }

    It 'returns nothing for unset or out-of-range FILETIME values' -TestCases @(
        @{ FileTime = [long]0 }
        @{ FileTime = [long]-1 }
        @{ FileTime = [long]::MaxValue }
    ) {
        param($FileTime)

        $helper = [TerminalSessions.WtsNative].Assembly.GetType('TerminalSessions.Native.WtsHelpers', $true)
        $convert = $helper.GetMethod('ConvertFileTimeToLocal', [System.Reflection.BindingFlags]'Static, NonPublic', $null, [type[]]@([long]), $null)
        $convert.Invoke($null, @($FileTime)) | Should -BeNullOrEmpty
    }

    It 'returns the same local logon time from every query path' {
        $session = Get-TerminalSession -ErrorAction Stop | Where-Object LogonTime | Select-Object -First 1
        if (-not $session) {
            Set-ItResult -Skipped -Because 'No session with a logon time is available'
            return
        }

        $session.LogonTime.Kind | Should -Be ([System.DateTimeKind]::Local)
        ($session | Get-TerminalInfo -ErrorAction Stop).LogonTime | Should -Be $session.LogonTime
    }
}

Describe 'Format helpers' {
    It 'colours online and disconnected states and leaves others plain' {
        [TerminalSessions.SessionFormat]::State('Active') | Should -Match 'Active'
        [TerminalSessions.SessionFormat]::State('Active') | Should -Not -Be 'Active'
        [TerminalSessions.SessionFormat]::State('Listen') | Should -Be 'Listen'
    }

    It 'formats idle time by its largest whole unit' -TestCases @(
        @{ Idle = [timespan]::new(1, 18, 0, 0); Expected = '1d18h' }
        @{ Idle = [timespan]::new(0, 16, 49, 7); Expected = '16h49m' }
        @{ Idle = [timespan]::new(0, 0, 3, 9); Expected = '3m9s' }
    ) {
        param($Idle, $Expected)

        $text = [TerminalSessions.SessionFormat]::Idle($Idle) -replace '\e\[[\d;]*m'
        $text | Should -Be $Expected
    }

    It 'joins domain and user' {
        [TerminalSessions.SessionFormat]::User('PERSCORP', 'admjoe') | Should -Be 'PERSCORP\admjoe'
        [TerminalSessions.SessionFormat]::User('', 'admjoe') | Should -Be 'admjoe'
    }

    It 'labels client and WTS results with their computer and session' {
        $session = $localSessions | Select-Object -First 1
        if (-not $session) {
            Set-ItResult -Skipped -Because 'No interactive user sessions are available'
            return
        }

        $info = $session | Get-TerminalInfo -ErrorAction Stop
        $info.ComputerName | Should -Be $session.ComputerName
        $client = Get-TerminalClientInfo -ComputerName $session.ComputerName -SessionId $session.SessionId -ErrorAction Stop
        $client.ComputerName | Should -Be $session.ComputerName
        $client.SessionId | Should -Be $session.SessionId
    }
}

Describe 'Online help' {
    It 'points <Name> at its page on the docs site' -TestCases @(
        'Get-TerminalSession', 'Get-TerminalInfo', 'Get-TerminalClientInfo', 'Send-TerminalMessage', 'Disconnect-TerminalSession', 'Remove-TerminalSession' |
            ForEach-Object { @{ Name = $_ } }
    ) {
        param($Name)

        $expected = "https://x64.se/TerminalSessions/cmdlets/$($Name.ToLowerInvariant())/"
        (Get-Command $Name).HelpUri | Should -Be $expected
        $link = (Get-Help $Name).relatedLinks.navigationLink | Where-Object uri | Select-Object -First 1
        $link.uri | Should -Be $expected
    }
}
