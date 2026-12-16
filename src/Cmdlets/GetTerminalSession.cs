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

  /// <summary>Skips per-session lookups for client names, idle times, and logon times.</summary>
  [Parameter]
  public SwitchParameter Simple { get; set; }

  /// <summary>Allows up to four concurrent per-session lookups on direct WTS connections.</summary>
  [Parameter(ParameterSetName = "ByComputerName")]
  public SwitchParameter Parallel { get; set; }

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
    if (Parallel.IsPresent && Credential is not null) {
      ThrowTerminatingError(new ErrorRecord(
        new ArgumentException("Parallel requires a direct WTS connection."),
        "ParallelRequiresDirectWts", ErrorCategory.InvalidArgument, nameof(Parallel)));
    }

    if (Session is not null) {
      WriteSessions(Session.ComputerName);
      return;
    }

    foreach (string computerName in ComputerName)
      WriteSessions(computerName);
  }

  private void WriteSessions(string computerName) {
    try {
      bool verbose = IsVerboseEnabled;
      if (verbose)
        WriteVerbose($"Querying {(Simple.IsPresent ? "basic" : "detailed")} sessions on '{computerName}' via {(IsRemote ? "PowerShell remoting" : "direct WTS")}.");

      int state = State.HasValue ? (int)State.Value : -1;
      bool reportFailures = verbose && !Simple.IsPresent;
      IEnumerable<object> records = IsRemote
        ? QueryRemoteSessions(computerName, state, reportFailures)
        : reportFailures
          ? WtsEndpoint.GetSessionsWithFailures(computerName, OnlineOnly.IsPresent, state, Parallel.IsPresent)
          : WtsEndpoint.GetSessions(computerName, Simple.IsPresent, OnlineOnly.IsPresent, state, Parallel.IsPresent);

      foreach (object record in records) {
        if (record is string failure)
          WriteVerbose($"'{computerName}': {failure}");
        else
          WriteObject(record);
      }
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

  private IEnumerable<object> QueryRemoteSessions(string computerName, int state, bool reportFailures) {
    var arguments = new Hashtable {
      ["Simple"] = Simple.IsPresent,
      ["OnlineOnly"] = OnlineOnly.IsPresent,
      ["State"] = state,
      ["ReportFailures"] = reportFailures
    };
    var records = GetRemoteTarget(computerName).Invoke("Sessions", arguments, RemoteWtsTarget.DefaultTimeoutSeconds, StopToken);
    foreach (PSObject record in records) {
      if (record.BaseObject is string failure) {
        yield return failure;
        continue;
      }

      SessionInfo session = Simple.IsPresent
        ? RemoteWtsTarget.Rehydrate<SessionInfo>(record)
        : RemoteWtsTarget.Rehydrate<SessionInfoExtra>(record);
      // Keep the address the caller supplied so later cmdlets target the same host.
      session.ComputerName = computerName;
      yield return session;
    }
  }
}
