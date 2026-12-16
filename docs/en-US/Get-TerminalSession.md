---
external help file: TerminalSessions.dll-Help.xml
Module Name: TerminalSessions
online version: https://x64.se/TerminalSessions/cmdlets/get-terminalsession/
schema: 2.0.0
---

# Get-TerminalSession

## SYNOPSIS

Enumerates sessions on Windows Terminal Services hosts.

## SYNTAX

### ByComputerName (Default)

```
Get-TerminalSession [[-ComputerName] <String[]>] [-Detailed] [-Simple] [-Parallel] [-OnlineOnly] [-State <WtsConnectState>]
 [-Credential <PSCredential>] [-ConfigurationName <String>] [<CommonParameters>]
```

### BySession

```
Get-TerminalSession -Session <PSSession> [-Detailed] [-Simple] [-OnlineOnly] [-State <WtsConnectState>]
 [<CommonParameters>]
```

## DESCRIPTION

The Get-TerminalSession cmdlet retrieves all active and disconnected sessions on one or more Windows Terminal Services hosts.
It uses the WTSEnumerateSessionsExW API to query session information including session ID, state, user name, domain, client information, idle time, and logon time when available.

Credential opens one temporary PowerShell session per computer, runs a local WTS query on the target, and removes the session when the command ends. Without Credential or Session, the cmdlet calls the WTS API directly.
Session runs the same query through an existing PSSession, which remains open for later calls.
The remote PowerShell endpoint must support remoting and allow FullLanguage. The query loads the local TerminalSessions binary into the remote PowerShell process as needed, without installing a module or copying a DLL to disk. Restricted endpoints such as JEA and hosts whose application-control policy blocks in-memory assembly loading cannot use this query path.
The account needs access to the PowerShell endpoint and permission to enumerate WTS sessions.
The remote identity applies to the query. A later cmdlet in the pipeline runs under its own security context.

## EXAMPLES

### Example 1: Get all sessions on the local computer

```powershell
PS C:\> Get-TerminalSession
```

This command retrieves all sessions on the local computer.  

### Example 2: Get sessions from multiple computers

```powershell
PS C:\> Get-TerminalSession -ComputerName "Server01", "Server02"
```

This command retrieves sessions from two remote computers named Server01 and Server02.  

### Example 3: Get sessions from pipeline

```powershell
PS C:\> "Server01", "Server02", "Server03" | Get-TerminalSession
```

This command retrieves sessions from multiple computers passed through the pipeline.  

### Example 4: Filter disconnected sessions

```powershell
PS C:\> Get-TerminalSession -State Disconnected
```

This command retrieves all disconnected sessions on the local computer.

### Example 5: Query a remote host with alternate credentials

```powershell
PS C:\> $credential = Get-Credential
PS C:\> Get-TerminalSession -ComputerName Server01 -Credential $credential
```

This runs the query on Server01 through PowerShell remoting and returns detailed session objects.

### Example 6: Run two queries through the same PSSession

```powershell
$credential = Get-Credential
$session = New-PSSession -ComputerName Server01 -Credential $credential -ErrorAction Stop
try {
    Get-TerminalSession -Session $session
    Get-TerminalSession -Session $session -State Active
}
finally {
    Remove-PSSession -Session $session
}
```

Both queries reuse the connection to Server01 and the query code loaded into that session. The caller closes the session after the final query.

## PARAMETERS

### -ComputerName

Specifies one or more computer names to query for sessions.
If omitted, the cmdlet queries the local computer.
You can specify multiple computer names separated by commas or pass them through the pipeline.

```yaml
Type: String[]
Parameter Sets: ByComputerName
Aliases:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName, ByValue)
Accept wildcard characters: False
```

### -ConfigurationName

The remoting endpoint for the temporary session that Credential opens, such as Microsoft.PowerShell or PowerShell.7.
Requires Credential.

```yaml
Type: String
Parameter Sets: ByComputerName
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```
### -Credential

Specifies the credential for the remote PowerShell connection. Use Get-Credential to create it.

```yaml
Type: PSCredential
Parameter Sets: ByComputerName
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Detailed

Accepted for compatibility. Idle and logon times are included by default. Use Simple to skip them.

```yaml
Type: SwitchParameter
Parameter Sets: (All)
Aliases: Details

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -OnlineOnly

Excludes disconnected sessions. When combined with State, both filters apply.

```yaml
Type: SwitchParameter
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Session

Uses an open PSSession created with New-PSSession. The caller owns the session and can reuse it for later queries.

```yaml
Type: PSSession
Parameter Sets: BySession
Aliases:

Required: True
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Parallel

Runs up to four per-session lookups concurrently for detailed queries to a remote host over direct WTS. By default, lookups run one at a time. Simple only enumerates sessions.

```yaml
Type: SwitchParameter
Parameter Sets: ByComputerName
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Simple

Returns basic SessionInfo objects without looking up client names, idle times, or logon times.

The ClientName property is always null and is omitted from the default table. Use the default detailed query if your script filters or groups sessions by client name.

```yaml
Type: SwitchParameter
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -State

Returns sessions in the specified connection state.

```yaml
Type: WtsConnectState
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

## INPUTS

### System.String[]

## OUTPUTS

### TerminalSessions.SessionInfoExtra

The default detailed result includes idle and logon times when available.

### TerminalSessions.SessionInfo

The basic result returned by Simple.

## NOTES

## RELATED LINKS
