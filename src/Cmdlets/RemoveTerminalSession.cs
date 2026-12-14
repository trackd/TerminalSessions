using System;
using System.Management.Automation;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// <para type="synopsis">Removes a session from a Windows host.</para>
/// <para type="description">Removes a session from a Windows host through the WTSLogoffSession API.</para>
/// </summary>
[Cmdlet(
  VerbsCommon.Remove, "TerminalSession",
  SupportsShouldProcess = true,
  ConfirmImpact = ConfirmImpact.High,
  DefaultParameterSetName = "BySessionInfo"
)]
[Alias("Remove-WTSSession", "rts")]
[OutputType(typeof(bool), typeof(RemoveSessionResult))]
public class RemoveTerminalSession : PSCmdlet
{
  /// <summary>
  /// <para type="description">The session info object returned from Get-WTSSession.</para>
  /// </summary>
  [Parameter(
      ValueFromPipeline = true,
      ParameterSetName = "BySessionInfo",
      Mandatory = true
  )]
  public SessionInfo? SessionInfo { get; set; }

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
  public SwitchParameter WaitForLogoff { get; set; }

  [Parameter]
  public SwitchParameter Force { get; set; }
  [Parameter]
  public SwitchParameter PassThru { get; set; }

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
    if ((Force.IsPresent && !explicitConfirmation && !preview) || ShouldProcess(target, "Log off"))
      _sessions.Add(session);
  }

  protected override void EndProcessing()
  {
    bool wait = WaitForLogoff.IsPresent;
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
            result = WtsNative.WTSLogoffSession(server, session.SessionId, wait);
          }
          catch (System.ComponentModel.Win32Exception error)
          {
            WriteError(new ErrorRecord(error, "RemoveTerminalSession", ErrorCategory.InvalidOperation, session));
            continue;
          }

          WriteObject(PassThru.IsPresent ? (object)new RemoveSessionResult(session, result) : result);
        }
      }
      finally
      {
        WtsNative.WTSCloseServer(server);
      }
    }
  }
}
