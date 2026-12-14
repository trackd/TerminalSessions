using System;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// <para type="description">Enumerates all the sessions available on Windows hosts through the WTSEnumerateSessionsExW API.</para>
/// </summary>
[Cmdlet(VerbsCommon.Get, "TerminalSession", DefaultParameterSetName = "ByComputerName")]
[Alias("Get-WTSSession", "gts")]
[OutputType(typeof(SessionInfo), typeof(SessionInfoExtra))]
public class GetTerminalSession : PSCmdlet
{
  /// <summary>
  /// <para type="description">A list of hosts to query the sessions for. Omit this parameter to check the local host.</para>
  /// </summary>
  [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, Position = 0, ParameterSetName = "ByComputerName")]
  [ValidateNotNullOrEmpty]
  public string[] ComputerName { get; set; } = [Environment.MachineName];

  /// <summary>
  /// <para type="description">If set, retrieves additional details about each session such as idle time and logon time.</para>
  /// </summary>
  [Parameter]
  [Alias("Details")]
  public SwitchParameter Detailed { get; set; }

  /// <summary>
  /// <para type="description">If set, filters out disconnected sessions.</para>
  /// </summary>
  [Parameter]
  public SwitchParameter OnlineOnly { get; set; }

  /// <summary>
  /// <para type="description">Returns sessions in the specified connection state.</para>
  /// </summary>
  [Parameter]
  public WtsConnectState? State { get; set; }

  /// <summary>
  /// <para type="description">Queries the target through PowerShell remoting using the supplied credential.</para>
  /// </summary>
  [Parameter(ParameterSetName = "ByComputerName")]
  [ValidateNotNull]
  public PSCredential? Credential { get; set; }

  /// <summary>
  /// <para type="description">Queries the target through an existing PowerShell session supplied by the caller.</para>
  /// </summary>
  [Parameter(Mandatory = true, ParameterSetName = "BySession")]
  [ValidateNotNull]
  public PSSession? Session { get; set; }

  protected override void ProcessRecord()
  {
    if (Session is not null)
    {
      WriteSessions(Session.ComputerName);
      return;
    }

    foreach (string computerName in ComputerName)
      WriteSessions(computerName);
  }

  private void WriteSessions(string computerName)
  {
    try
    {
      IEnumerable<SessionInfo> sessions = Credential is null && Session is null
        ? QueryWtsSessions(computerName)
        : RemoteSessionQuery.GetSessions(InvokeCommand, computerName, Credential, Session, Detailed.IsPresent);
      if (OnlineOnly.IsPresent)
        sessions = sessions.Where(session => session.State != WtsConnectState.Disconnected);
      if (State is WtsConnectState state)
        sessions = sessions.Where(session => session.State == state);

      WriteObject(sessions, true);
    }
    catch (PipelineStoppedException)
    {
      throw;
    }
    catch (Exception error)
    {
      WriteError(new ErrorRecord(error, "GetTerminalSession", ErrorCategory.InvalidOperation, computerName));
    }
  }

  private SessionInfo[] QueryWtsSessions(string computerName)
  {
    IntPtr server = WtsNative.WTSOpenServerEx(computerName);
    try
    {
      return Detailed.IsPresent
        ? WtsNative.WTSEnumerateSessionsWithDetails(server, computerName)
        : WtsNative.WTSEnumerateSessionsExtra(server, computerName);
    }
    finally
    {
      WtsNative.WTSCloseServer(server);
    }
  }
}
