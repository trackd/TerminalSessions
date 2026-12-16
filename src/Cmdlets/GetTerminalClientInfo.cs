using System;
using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using TerminalSessions.Remoting;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// <para type="synopsis">Retrieves client information for a session on a Windows host.</para>
/// <para type="description">Retrieves client information for a session on a Windows host through the WTSQueryClientInfo API.</para>
/// </summary>
[Cmdlet(VerbsCommon.Get, "TerminalClientInfo",
  HelpUri = "https://x64.se/TerminalSessions/cmdlets/get-terminalclientinfo/",
  DefaultParameterSetName = "BySessionInfo")]
[Alias("Get-WTSClientInfo", "gtc")]
[OutputType(typeof(ClientInfo))]
public class GetTerminalClientInfo : WtsCmdlet {
  /// <summary>
  /// <para type="description">The session info object returned from Get-WTSSession.</para>
  /// </summary>
  [Parameter(ValueFromPipeline = true, ParameterSetName = "BySessionInfo", Mandatory = true)]
  public SessionInfo? SessionInfo { get; set; }

  [Parameter(ValueFromPipelineByPropertyName = true, ParameterSetName = "ByManual")]
  [ValidateNotNullOrEmpty]
  public string ComputerName { get; set; } = string.Empty;

  [Parameter(ValueFromPipelineByPropertyName = true, Mandatory = true, ParameterSetName = "ByManual")]
  [ValidateRange(1, uint.MaxValue)]
  public uint SessionId { get; set; }

  /// <summary>Runs the query through a temporary PowerShell remoting session that uses this credential.</summary>
  [Parameter]
  [Credential]
  [ValidateNotNull]
  public PSCredential? Credential { get; set; }

  /// <summary>The remoting endpoint for the temporary session that Credential opens.</summary>
  [Parameter]
  [ValidateNotNullOrEmpty]
  public string? ConfigurationName { get; set; }

  /// <summary>Runs the query through an existing PowerShell session supplied by the caller.</summary>
  [Parameter]
  [ValidateNotNull]
  public PSSession? Session { get; set; }

  /// <inheritdoc/>
  protected override PSCredential? RemoteCredential => Credential;
  /// <inheritdoc/>
  protected override PSSession? RemoteSession => Session;
  /// <inheritdoc/>
  protected override string? RemoteConfigurationName => ConfigurationName;

  private readonly List<SessionInfo> _sessions = [];

  /// <inheritdoc/>
  protected override void ProcessRecord() {
    if (SessionInfo is not null) {
      if (SessionInfo.State.IsInactive() || TerminalSessions.Native.WtsHelpers.IsConsole(SessionInfo.SessionName)) {
        if (IsVerboseEnabled)
          WriteVerbose($"Session {SessionInfo.SessionId} on {SessionInfo.ComputerName} has no remote client (State: {SessionInfo.State}, SessionName: {SessionInfo.SessionName}). Skipping.");
        return;
      }
      _sessions.Add(SessionInfo);
      return;
    }

    // Without session state, always try.
    _sessions.Add(new SessionInfo {
      ComputerName = string.IsNullOrEmpty(ComputerName) ? DefaultComputerName : ComputerName,
      SessionId = SessionId
    });
  }

  /// <inheritdoc/>
  protected override void EndProcessing() {
    RunPerSession(
      _sessions,
      "GetTerminalClientInfo",
      WtsEndpoint.GetClientInfo,
      "Client",
      new Hashtable(),
      record => RemoteWtsTarget.Rehydrate<ClientInfo>(record),
      (session, info) => {
        var client = (ClientInfo)info;
        client.ComputerName = session.ComputerName;
        client.SessionId = session.SessionId;
        WriteObject(client);
      });
  }
}
