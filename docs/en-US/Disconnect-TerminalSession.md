---
external help file: TerminalSessions.dll-Help.xml
Module Name: TerminalSessions
online version: https://github.com/trackd/TerminalSessions/blob/main/docs/en-US/Disconnect-TerminalSession.md
schema: 2.0.0
---

# Disconnect-TerminalSession

## SYNOPSIS

Disconnects a user session from a Windows Terminal Services host without logging off the user.

## SYNTAX

### BySessionInfo (Default)

```
Disconnect-TerminalSession -SessionInfo <SessionInfo> [-WaitForDisconnect] [-Force]
 [-Credential <PSCredential>] [-ConfigurationName <String>] [-Session <PSSession>] [<CommonParameters>]
```

### ByManual

```
Disconnect-TerminalSession [-ComputerName <String>] -SessionId <UInt32> [-WaitForDisconnect] [-Force]
 [-Credential <PSCredential>] [-ConfigurationName <String>] [-Session <PSSession>] [<CommonParameters>]
```

## DESCRIPTION

The Disconnect-TerminalSession cmdlet disconnects a user session on a local or remote Windows Terminal Services host.
Disconnecting a session leaves the user logged in, but their session is no longer active on the client.
You can specify the target session either by passing a SessionInfo object from the pipeline or by providing the computer name and session ID manually.

Without Credential or Session, the cmdlet calls the WTS API directly as the current user.
With either, every WTS call runs inside a PowerShell remoting session on the target, so it uses that session's identity.
The endpoint must allow FullLanguage. TerminalSessions loads its own binary into the remote process from memory on first use.
## EXAMPLES

### Example 1: Disconnect a session by manual parameters

```powershell
PS C:\> Disconnect-TerminalSession -ComputerName "SERVER01" -SessionId 5
```

Disconnect SessionId 5 on SERVER01

### Example 2: Disconnect a session using a SessionInfo object from the pipeline

```powershell
PS C:\> Get-TerminalSession -ComputerName "SERVER01" | Where-Object UserName -eq "jdoe" | Disconnect-TerminalSession
```

Disconnects the session for user "jdoe" on SERVER01.

## PARAMETERS

### -ComputerName

Specifies the target computer name.
Required for ByManual parameter set.

```yaml
Type: String
Parameter Sets: ByManual
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Force

Skips confirmation. A WhatIf preview still takes precedence.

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

### -ConfigurationName

The remoting endpoint for the temporary session that Credential opens, such as Microsoft.PowerShell or PowerShell.7.
Requires Credential.

```yaml
Type: String
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential

Runs the WTS calls through a temporary PowerShell remoting session to each computer that uses this credential.
The cmdlet opens one session per computer and removes it when the command ends.
Cannot be combined with Session.

```yaml
Type: PSCredential
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Session

Runs the WTS calls through an existing PowerShell session. The session stays open.
The first call loads TerminalSessions into the session, so later commands that reuse it skip that step.
When ComputerName is omitted, the session's computer name labels the results.
Cannot be combined with Credential.

```yaml
Type: PSSession
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```
### -SessionId

SessionId to disconnect.

```yaml
Type: UInt32
Parameter Sets: ByManual
Aliases:

Required: True
Position: Named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -SessionInfo

Specifies the session information object to query.
This parameter accepts SessionInfo objects from Get-TerminalSession and is mandatory.
The object must contain the ComputerName and SessionId properties.

```yaml
Type: SessionInfo
Parameter Sets: BySessionInfo
Aliases:

Required: True
Position: Named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -WaitForDisconnect

The cmdlet waits for the disconnect by default. Use -WaitForDisconnect:$false to return after requesting it.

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

## INPUTS

### TerminalSessions.SessionInfo

### System.String

### System.UInt32

## OUTPUTS

### System.Boolean

## NOTES

## RELATED LINKS
