using System;
using System.Management.Automation;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// Disconnects a WTS session on a Windows host.
/// </summary>
[Cmdlet(
  VerbsCommunications.Disconnect, "TerminalSession",
  SupportsShouldProcess = true,
  ConfirmImpact = ConfirmImpact.High,
  DefaultParameterSetName = "BySessionInfo"
)]
[Alias("Disconnect-WTSSession", "dcts")]
[OutputType(typeof(bool))]
public class DisconnectTerminalSession : PSCmdlet
{
  /// <summary>
  /// The session info object returned from Get-WTSSession.
  /// </summary>
  [Parameter(
    ValueFromPipeline = true,
    Mandatory = true,
    ParameterSetName = "BySessionInfo"
  )]
  public SessionInfo SessionInfo { get; set; } = null!;

  [Parameter(
    ValueFromPipelineByPropertyName = true,
    Mandatory = true,
    ParameterSetName = "ByManual"
  )]
  [ValidateNotNullOrEmpty]
  public string ComputerName { get; set; } = null!;
  [Parameter(
    ValueFromPipelineByPropertyName = true,
    Mandatory = true,
    ParameterSetName = "ByManual"
  )]
  [ValidateRange(1, uint.MaxValue)]
  public uint SessionId { get; set; }
  [Parameter]
  public SwitchParameter WaitForDisconnect { get; set; }
  [Parameter]
  public SwitchParameter Force { get; set; }

  private readonly List<SessionInfo> _sessions = [];

  protected override void ProcessRecord()
  {
    SessionInfo session = SessionInfo ?? new SessionInfo
    {
      ComputerName = ComputerName,
      SessionId = SessionId
    };
    string target = $"Session {session.SessionId} for {session.UserName}@{session.ComputerName}";
    bool explicitConfirmation = MyInvocation.BoundParameters.ContainsKey("Confirm");
    bool preview = MyInvocation.BoundParameters.TryGetValue("WhatIf", out var whatIf)
      ? LanguagePrimitives.IsTrue(whatIf)
      : LanguagePrimitives.IsTrue(GetVariableValue("WhatIfPreference"));
    if ((Force.IsPresent && !explicitConfirmation && !preview) || ShouldProcess(target, "Disconnect"))
      _sessions.Add(session);
  }

  protected override void EndProcessing()
  {
    bool wait = !MyInvocation.BoundParameters.ContainsKey(nameof(WaitForDisconnect)) || WaitForDisconnect.IsPresent;
    foreach (var group in _sessions.GroupBy(session => session.ComputerName, StringComparer.OrdinalIgnoreCase))
    {
      IntPtr server;
      try
      {
        server = WtsNative.WTSOpenServerEx(group.Key);
      }
      catch (System.ComponentModel.Win32Exception error)
      {
        WriteError(new ErrorRecord(error, "TerminalSessionsServer", ErrorCategory.OpenError, group.Key));
        continue;
      }

      try
      {
        foreach (var session in group)
        {
          bool result;
          try
          {
            result = WtsNative.WTSDisconnectSession(server, session.SessionId, wait);
          }
          catch (System.ComponentModel.Win32Exception error)
          {
            WriteError(new ErrorRecord(error, "DisconnectTerminalSession", ErrorCategory.InvalidOperation, session));
            continue;
          }

          WriteObject(result);
        }
      }
      finally
      {
        WtsNative.WTSCloseServer(server);
      }
    }
  }
}
