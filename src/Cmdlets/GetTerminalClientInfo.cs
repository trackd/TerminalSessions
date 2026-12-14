using System;
using System.Management.Automation;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// <para type="synopsis">Retrieves client information for a session on a Windows host.</para>
/// <para type="description">Retrieves client information for a session on a Windows host through the WTSQueryClientInfo API.</para>
/// </summary>
[Cmdlet(VerbsCommon.Get, "TerminalClientInfo", DefaultParameterSetName = "BySessionInfo")]
[Alias("Get-WTSClientInfo", "gtc")]
[OutputType(typeof(ClientInfo))]
public class GetTerminalClientInfo : PSCmdlet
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
  public string? ComputerName { get; set; }

  [Parameter(
    ValueFromPipelineByPropertyName = true,
    Mandatory = true,
    ParameterSetName = "ByManual"
    )]
  [ValidateRange(1, uint.MaxValue)]
  public uint SessionId { get; set; }

  private readonly List<SessionInfo> _sessions = [];

  protected override void ProcessRecord()
  {
    if (ParameterSetName == "BySessionInfo" && SessionInfo is not null)
    {
      if (SessionInfo.State.IsInactive())
      {
        WriteVerbose($"Session {SessionInfo.SessionId} on {SessionInfo.ComputerName} has no client attached (State: {SessionInfo.State}). Skipping.");
        return;
      }
      _sessions.Add(SessionInfo);
    }
    else if (ParameterSetName == "ByManual" && ComputerName is not null)
    {
      // We don't have state info, so always try
      _sessions.Add(new SessionInfo {
        ComputerName = ComputerName,
        SessionId = SessionId
      });
    }
  }

  protected override void EndProcessing()
  {
    foreach (var group in _sessions.GroupBy(session => session.ComputerName, StringComparer.OrdinalIgnoreCase))
    {
      IntPtr server;
      try
      {
        server = WtsNative.WTSOpenServerEx(group.Key);
      }
      catch (System.ComponentModel.Win32Exception error)
      {
        WriteError(new ErrorRecord(error, "GetTerminalClientInfo", ErrorCategory.InvalidOperation, group.Key));
        continue;
      }

      try
      {
        foreach (var session in group)
        {
          ClientInfo info;
          try
          {
            info = WtsNative.WTSQueryClientInfo(server, session.SessionId);
          }
          catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
          {
            WriteError(new ErrorRecord(error, "GetTerminalClientInfo", ErrorCategory.InvalidOperation, session));
            continue;
          }

          WriteObject(info);
        }
      }
      finally
      {
        WtsNative.WTSCloseServer(server);
      }
    }
  }
}
