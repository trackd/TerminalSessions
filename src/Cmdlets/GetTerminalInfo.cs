using System;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using TerminalSessions.Remoting;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// <para type="synopsis">Retrieves WTS information for a session on a Windows host.</para>
/// <para type="description">Retrieves WTS information for a session on a Windows host through the WTSQueryWTSINFO API.</para>
/// </summary>
[Cmdlet(VerbsCommon.Get, "TerminalInfo",
  HelpUri = "https://x64.se/TerminalSessions/cmdlets/get-terminalinfo/",
  DefaultParameterSetName = "BySessionInfo")]
[Alias("Get-WTSInfo", "gti")]
[OutputType(typeof(WTSInfo))]
public class GetTerminalInfo : WtsCmdlet {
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
    _sessions.Add(SessionInfo ?? new SessionInfo {
      ComputerName = string.IsNullOrEmpty(ComputerName) ? DefaultComputerName : ComputerName,
      SessionId = SessionId
    });
  }

  /// <inheritdoc/>
  protected override void EndProcessing() {
    RunPerSession(
      _sessions,
      "GetTerminalInfo",
      WtsEndpoint.GetInfo,
      "Info",
      new System.Collections.Hashtable(),
      record => RemoteWtsTarget.Rehydrate<WTSInfo>(record),
      (session, info) => {
        // Label results with the computer name the caller used.
        ((WTSInfo)info).ComputerName = session.ComputerName;
        WriteObject(info);
      });
  }
}
