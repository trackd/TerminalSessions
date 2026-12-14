# TerminalSessions

PowerShell module for managing Windows Terminal Services (Remote Desktop Services) sessions.  

## Description

TerminalSessions provides cmdlets to query and manage user sessions on local and remote Windows computers. It uses native Windows APIs to retrieve detailed session information and perform administrative actions.  

## Installation

```powershell
Install-Module TerminalSessions
```

## Cmdlets

- **Get-TerminalSession** - List all sessions on Windows hosts
- **Get-TerminalClientInfo** - Get detailed client connection information
- **Get-TerminalInfo** - Get extended session statistics and timing
- **Remove-TerminalSession** - Log off user sessions
- **Disconnect-TerminalSession** - Disconnect user sessions
- **Send-TerminalMessage** - Send Terminal Messages and optionally receive a response

## Examples

```powershell
# Get all sessions on the local computer
Get-TerminalSession

# Get sessions from remote computers
Get-TerminalSession -ComputerName "Server01", "Server02"

# Get detailed session information
Get-TerminalSession -Detailed

# Get client connection details
Get-TerminalSession | Get-TerminalClientInfo

# Log off a disconnected session
Get-TerminalSession | Where-Object State -eq Disconnected | Remove-TerminalSession
```

see docs folder for more examples

## Building

```powershell
pwsh.exe -NoProfile -File .\build.ps1
```

GitHub Actions builds on Windows, tests the module on PowerShell 7 and Windows PowerShell 5.1, and retains the module, test reports, and tested .nupkg.
Run **Release** from the default branch for a minor release or **Release bugfix (+1 build)** for a patch.
Both publish the validated package to PowerShell Gallery and attach it to the GitHub release. Configure the repository secret `PSGALLERY_API_KEY` before dispatching.
