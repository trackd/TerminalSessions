using System;
using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// Disconnects a WTS session on a Windows host.
/// </summary>
[Cmdlet(
  VerbsCommunications.Disconnect, "TerminalSession",
  HelpUri = "https://x64.se/TerminalSessions/cmdlets/disconnect-terminalsession/",
  SupportsShouldProcess = true,
  ConfirmImpact = ConfirmImpact.High,
  DefaultParameterSetName = "BySessionInfo"
)]
[Alias("Disconnect-WTSSession", "dcts")]
[OutputType(typeof(bool))]
public class DisconnectTerminalSession : WtsCmdlet {
  /// <summary>
  /// The session info object returned from Get-WTSSession.
  /// </summary>
  [Parameter(ValueFromPipeline = true, Mandatory = true, ParameterSetName = "BySessionInfo")]
  public SessionInfo SessionInfo { get; set; } = null!;

  [Parameter(ValueFromPipelineByPropertyName = true, ParameterSetName = "ByManual")]
  [ValidateNotNullOrEmpty]
  public string ComputerName { get; set; } = string.Empty;

  [Parameter(ValueFromPipelineByPropertyName = true, Mandatory = true, ParameterSetName = "ByManual")]
  [ValidateRange(1, uint.MaxValue)]
  public uint SessionId { get; set; }

  [Parameter]
  public SwitchParameter WaitForDisconnect { get; set; }

  [Parameter]
  public SwitchParameter Force { get; set; }

  /// <summary>Runs the disconnect through a temporary PowerShell remoting session that uses this credential.</summary>
  [Parameter]
  [Credential]
  [ValidateNotNull]
  public PSCredential? Credential { get; set; }

  /// <summary>The remoting endpoint for the temporary session that Credential opens.</summary>
  [Parameter]
  [ValidateNotNullOrEmpty]
  public string? ConfigurationName { get; set; }

  /// <summary>Runs the disconnect through an existing PowerShell session supplied by the caller.</summary>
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
    SessionInfo session = SessionInfo ?? new SessionInfo {
      ComputerName = string.IsNullOrEmpty(ComputerName) ? DefaultComputerName : ComputerName,
      SessionId = SessionId
    };
    string target = SessionConfirmation.DescribeTarget(session);
    if ((Force.IsPresent && SessionConfirmation.CanSkipDefaultPrompt(this)) || ShouldProcess(target, "Disconnect"))
      _sessions.Add(session);
  }

  /// <inheritdoc/>
  protected override void EndProcessing() {
    bool wait = !MyInvocation.BoundParameters.ContainsKey(nameof(WaitForDisconnect)) || WaitForDisconnect.IsPresent;
    RunPerSession(
      _sessions,
      "DisconnectTerminalSession",
      (computerName, sessionIds) => WtsEndpoint.Disconnect(computerName, sessionIds, wait),
      "Disconnect",
      new Hashtable { ["Wait"] = wait },
      record => LanguagePrimitives.ConvertTo<bool>(record),
      (_, result) => WriteObject(result));
  }
}
