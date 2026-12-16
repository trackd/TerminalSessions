using System;
using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using TerminalSessions.Remoting;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// <para type="description">Enumerates all the sessions available on Windows hosts through the WTSEnumerateSessionsExW API.</para>
/// </summary>
[Cmdlet(VerbsCommon.Get, "TerminalSession",
  HelpUri = "https://x64.se/TerminalSessions/cmdlets/get-terminalsession/",
  DefaultParameterSetName = "ByComputerName")]
[Alias("Get-WTSSession", "gts")]
[OutputType(typeof(SessionInfo), typeof(SessionInfoExtra))]
public class GetTerminalSession : WtsCmdlet {
  /// <summary>
  /// <para type="description">A list of hosts to query the sessions for. Omit this parameter to check the local host.</para>
  /// </summary>
  [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, Position = 0, ParameterSetName = "ByComputerName")]
  [ValidateNotNullOrEmpty]
  public string[] ComputerName { get; set; } = [Environment.MachineName];

  /// <summary>
  /// <para type="description">Accepted for compatibility. Session details are always included.</para>
  /// </summary>
  [Parameter]
  [Alias("Details")]
  public SwitchParameter Detailed { get; set; }

  /// <summary>Skips the per-session query for idle and logon times.</summary>
  [Parameter]
  public SwitchParameter Simple { get; set; }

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
  /// <para type="description">Queries each computer through a temporary PowerShell remoting session that uses this credential.</para>
  /// </summary>
  [Parameter(ParameterSetName = "ByComputerName")]
  [Credential]
  [ValidateNotNull]
  public PSCredential? Credential { get; set; }

  /// <summary>
  /// <para type="description">The remoting endpoint for the temporary session that Credential opens.</para>
  /// </summary>
  [Parameter(ParameterSetName = "ByComputerName")]
  [ValidateNotNullOrEmpty]
  public string? ConfigurationName { get; set; }

  /// <summary>
  /// <para type="description">Queries the target through an existing PowerShell session supplied by the caller.</para>
  /// </summary>
  [Parameter(Mandatory = true, ParameterSetName = "BySession")]
  [ValidateNotNull]
  public PSSession? Session { get; set; }

  /// <inheritdoc/>
  protected override PSCredential? RemoteCredential => Credential;
  /// <inheritdoc/>
  protected override PSSession? RemoteSession => Session;
  /// <inheritdoc/>
  protected override string? RemoteConfigurationName => ConfigurationName;

  /// <inheritdoc/>
  protected override void ProcessRecord() {
    if (Session is not null) {
      WriteSessions(Session.ComputerName);
      return;
    }

    foreach (string computerName in ComputerName)
      WriteSessions(computerName);
  }

  private void WriteSessions(string computerName) {
    try {
      int state = State.HasValue ? (int)State.Value : -1;
      IEnumerable<SessionInfo> sessions = IsRemote
        ? QueryRemoteSessions(computerName, state)
        : WtsEndpoint.GetSessions(computerName, Simple.IsPresent, OnlineOnly.IsPresent, state);

      WriteObject(sessions, true);
    }
    catch (OperationCanceledException) when (StopToken.IsCancellationRequested) {
      throw new PipelineStoppedException();
    }
    catch (PipelineStoppedException) {
      throw;
    }
    catch (Exception error) {
      WriteError(new ErrorRecord(error, "GetTerminalSession", ErrorCategory.InvalidOperation, computerName));
    }
  }

  private SessionInfo[] QueryRemoteSessions(string computerName, int state) {
    var arguments = new Hashtable {
      ["Simple"] = Simple.IsPresent,
      ["OnlineOnly"] = OnlineOnly.IsPresent,
      ["State"] = state
    };
    var records = GetRemoteTarget(computerName).Invoke("Sessions", arguments, RemoteWtsTarget.DefaultTimeoutSeconds, StopToken);
    var sessions = new SessionInfo[records.Count];
    for (int index = 0; index < records.Count; index++) {
      SessionInfo session = Simple.IsPresent
        ? RemoteWtsTarget.Rehydrate<SessionInfo>(records[index])
        : RemoteWtsTarget.Rehydrate<SessionInfoExtra>(records[index]);
      // Keep the address the caller supplied so later cmdlets target the same host.
      session.ComputerName = computerName;
      sessions[index] = session;
    }
    return sessions;
  }
}
