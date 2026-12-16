---
external help file: TerminalSessions.dll-Help.xml
Module Name: TerminalSessions
online version: https://github.com/trackd/TerminalSessions/blob/main/docs/en-US/Send-TerminalMessage.md
schema: 2.0.0
---

# Send-TerminalMessage

## SYNOPSIS

Sends a popup message to a Windows Terminal Services session on a specified computer.

## SYNTAX

### BySessionInfo (Default)

```
Send-TerminalMessage -SessionInfo <SessionInfo> [-Title] <String> [-Body] <String> [-Type <MessageBoxType>]
 [-TimeoutSeconds <Int32>]
 [-Credential <PSCredential>] [-ConfigurationName <String>] [-Session <PSSession>] [<CommonParameters>]
```

### ByManual

```
Send-TerminalMessage [[-ComputerName] <String>] [-SessionId] <UInt32> [-Title] <String> [-Body] <String>
 [-Type <MessageBoxType>] [-TimeoutSeconds <Int32>]
 [-Credential <PSCredential>] [-ConfigurationName <String>] [-Session <PSSession>] [<CommonParameters>]
```

## DESCRIPTION

The Send-TerminalMessage cmdlet sends a popup message dialog to a user session on a local or remote Windows Terminal Services host.
You can specify the target session either by computer name and session ID, or by passing a SessionInfo object from the pipeline.
The dialog can be customized with a title, body, timeout, and button style.
By default, the cmdlet submits the message and returns without waiting for the user.
Specify Type or TimeoutSeconds to wait for a response.
Result order follows completion order and may differ from input order. The cmdlet sends up to 16 messages at the same time on background threads. With Credential or Session, it sends one request per computer, and the target sends that computer's messages in parallel. Stopping the pipeline cancels queued sends and returns without waiting for sends that are already running. A message Windows has already delivered stays visible until the recipient answers or the dialog times out.

Without Credential or Session, the cmdlet calls the WTS API directly as the current user.
With either, every WTS call runs inside a PowerShell remoting session on the target, so it uses that session's identity.
The endpoint must allow FullLanguage. TerminalSessions loads its own binary into the remote process from memory on first use.
## EXAMPLES

### Example 1: Send a simple message to a session

```powershell
PS C:\> Send-TerminalMessage -ComputerName "SERVER01" -SessionId 5 -Title "Maintenance" -Body "Your session will be logged off in 10 minutes."
```

### Example 2: Send a message with a response dialog

```powershell
PS C:\> Send-TerminalMessage -ComputerName "SERVER01" -SessionId 5 -Title "Confirm" -Body "Do you wish to continue?" -Type BUTTON_YESNO
```

### Example 3: Send a message using a SessionInfo object from the pipeline

```powershell
PS C:\> Get-TerminalSession -ComputerName "SERVER01" | Where-Object UserName -eq "jdoe" | Send-TerminalMessage -Title "Alert" -Body "Please save your work."
```

## PARAMETERS

### -Body

The body text of the message dialog.

```yaml
Type: String
Parameter Sets: (All)
Aliases:

Required: True
Position: 3
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ComputerName

Specifies the target computer name.
Required for ByManual parameter set.

```yaml
Type: String
Parameter Sets: ByManual
Aliases:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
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

Specifies the session ID to receive the message.
Required for ByManual parameter set.

```yaml
Type: UInt32
Parameter Sets: ByManual
Aliases:

Required: True
Position: 1
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -SessionInfo

Specifies the session info object to receive the message.
Used in BySessionInfo parameter set, accepts pipeline input.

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

### -TimeoutSeconds

Timeout for the message (in seconds).
Sets the response wait from 1 to 300 seconds. The default is 60 seconds when a response is requested.

```yaml
Type: Int32
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title

The title of the message dialog.

```yaml
Type: String
Parameter Sets: (All)
Aliases:

Required: True
Position: 2
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type

MessageBoxType for getting a response from the message.
Optional; if not specified, a simple OK dialog is shown.

```yaml
Type: MessageBoxType
Parameter Sets: (All)
Aliases:
Accepted values: DEFAULT_BUTTON1, BUTTON_OK, BUTTON_OKCANCEL, BUTTON_ABORTRETRYIGNORE, BUTTON_YESNOCANCEL, BUTTON_YESNO, BUTTON_RETRYCANCEL, BUTTON_CANCELTRYCONTINUE, ICON_STOP, ICON_QUESTION, ICON_EXCLAMATION, ICON_INFORMATION, DEFAULT_BUTTON2, DEFAULT_BUTTON3, DEFAULT_BUTTON4, BUTTON_HELP, MB_SETFOREGROUND, MB_DEFAULT_DESKTOP_ONLY, MB_TOPMOST, MB_RIGHT, MB_RTLREADING, MB_SERVICE_NOTIFICATION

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

### TerminalSessions.SendMessageResult

Each result identifies the target computer and session. Check Success before using Response.
NoWait indicates that Windows accepted the message without waiting for a reply.
Timeout indicates that Windows displayed the dialog without receiving an answer before the timeout.
On a native failure, Success is false, Response is empty, and Error and NativeErrorCode identify the failure.

## NOTES

## RELATED LINKS
