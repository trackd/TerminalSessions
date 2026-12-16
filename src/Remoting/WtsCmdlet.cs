using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using TerminalSessions.Remoting;

namespace TerminalSessions.Cmdlets;

/// <summary>
/// Shared target handling for the TerminalSessions cmdlets. Without -Credential or -Session the
/// cmdlets call WTS directly. With either, every WTS call runs inside a PowerShell remoting
/// session on the target.
/// </summary>
public abstract class WtsCmdlet : PSCmdlet, IDisposable {
  /// <summary>Whether verbose diagnostics should be collected for this invocation.</summary>
  protected bool IsVerboseEnabled {
    get {
      if (MyInvocation.BoundParameters.TryGetValue("Verbose", out object value))
        return value is SwitchParameter enabled && enabled.IsPresent;

      return LanguagePrimitives.TryConvertTo(GetVariableValue("VerbosePreference"), out ActionPreference preference) &&
        preference is not (ActionPreference.SilentlyContinue or ActionPreference.Ignore);
    }
  }

  private readonly CancellationTokenSource _stop = new();
  private readonly Dictionary<string, RemoteWtsTarget> _targets = new(StringComparer.OrdinalIgnoreCase);
  private RemoteWtsTarget? _sessionTarget;
  private bool _disposed;

  /// <summary>The credential for a temporary remoting session, if any.</summary>
  protected abstract PSCredential? RemoteCredential { get; }

  /// <summary>The caller's remoting session, if any.</summary>
  protected abstract PSSession? RemoteSession { get; }

  /// <summary>The remoting endpoint for a temporary session, if any.</summary>
  protected abstract string? RemoteConfigurationName { get; }

  /// <summary>True when WTS calls run through PowerShell remoting.</summary>
  protected bool IsRemote => RemoteCredential is not null || RemoteSession is not null;

  /// <summary>Signals when the pipeline stops.</summary>
  protected CancellationToken StopToken => _stop.Token;

  /// <summary>The computer name used when the caller supplies none.</summary>
  protected string DefaultComputerName => RemoteSession?.ComputerName ?? Environment.MachineName;

  /// <inheritdoc/>
  protected override void BeginProcessing() {
    if (RemoteCredential is not null && RemoteSession is not null)
      ThrowArgument("Supply either -Credential or -Session, not both.", "Credential");
    if (!string.IsNullOrEmpty(RemoteConfigurationName) && RemoteCredential is null)
      ThrowArgument("-ConfigurationName applies to the temporary session that -Credential opens.", "ConfigurationName");
    if (RemoteCredential is not null && string.IsNullOrWhiteSpace(RemoteCredential.UserName))
      ThrowArgument("Supply a credential with a user name.", "Credential");
  }

  /// <inheritdoc/>
  protected override void StopProcessing() => _stop.Cancel();

  /// <summary>Returns the remoting target for a computer, opening a temporary session once per computer.</summary>
  private protected RemoteWtsTarget GetRemoteTarget(string computerName) {
    if (RemoteSession is not null) {
      // A session ID only means something on its own server. Never run one computer's
      // session IDs on the host that -Session happens to connect to.
      if (!string.Equals(computerName, RemoteSession.ComputerName, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException(
          $"-Session is connected to {RemoteSession.ComputerName}, but the target is on {computerName}. " +
          $"Use a session connected to {computerName}, or omit -Session.",
          "Session");
      return _sessionTarget ??= RemoteWtsTarget.FromSession(RemoteSession);
    }

    if (!_targets.TryGetValue(computerName, out var target)) {
      try {
        target = RemoteWtsTarget.Open(InvokeCommand, computerName, RemoteCredential, RemoteConfigurationName);
      }
      catch (ActionPreferenceStopException stopped) when (stopped.ErrorRecord?.Exception is not null) {
        // Report the remoting failure itself rather than the -ErrorAction Stop wrapper.
        throw stopped.ErrorRecord.Exception;
      }
      _targets.Add(computerName, target);
    }
    return target;
  }

  /// <summary>
  /// Runs a per-session operation for each computer and writes each result or error.
  /// </summary>
  /// <param name="sessions">The sessions to act on.</param>
  /// <param name="errorId">The error ID for per-session failures.</param>
  /// <param name="local">Runs the operation through direct WTS calls.</param>
  /// <param name="operation">The remote endpoint operation.</param>
  /// <param name="remoteArguments">Extra arguments for the remote operation.</param>
  /// <param name="rehydrate">Converts a remote record into the local result.</param>
  /// <param name="write">Writes one result for its session.</param>
  private protected void RunPerSession(
    IEnumerable<SessionInfo> sessions,
    string errorId,
    Func<string, uint[], object[]> local,
    string operation,
    Hashtable remoteArguments,
    Func<PSObject, object> rehydrate,
    Action<SessionInfo, object> write) {
    foreach (var group in sessions.GroupBy(session => session.ComputerName, StringComparer.OrdinalIgnoreCase)) {
      SessionInfo[] items = [.. group];
      uint[] sessionIds = [.. items.Select(session => session.SessionId)];
      object[] results;
      try {
        if (IsRemote) {
          var arguments = (Hashtable)remoteArguments.Clone();
          arguments["SessionId"] = sessionIds;
          var records = GetRemoteTarget(group.Key).Invoke(operation, arguments, RemoteWtsTarget.DefaultTimeoutSeconds, StopToken);
          results = [.. records.Select(record => (object?)RemoteWtsTarget.AsError(record) ?? rehydrate(record))];
        }
        else {
          results = local(group.Key, sessionIds);
        }
      }
      catch (OperationCanceledException) when (StopToken.IsCancellationRequested) {
        throw new PipelineStoppedException();
      }
      catch (Exception error) when (error is not PipelineStoppedException) {
        WriteError(new ErrorRecord(error, "TerminalSessionsServer", ErrorCategory.OpenError, group.Key));
        continue;
      }

      if (results.Length != items.Length) {
        WriteError(new ErrorRecord(
          new InvalidOperationException($"{group.Key} returned {results.Length} results for {items.Length} sessions."),
          "TerminalSessionsResultCount", ErrorCategory.InvalidResult, group.Key));
        continue;
      }

      for (int index = 0; index < items.Length; index++) {
        if (results[index] is WtsError failure)
          WriteError(new ErrorRecord(failure.ToException(), errorId, ErrorCategory.InvalidOperation, items[index]));
        else
          write(items[index], results[index]);
      }
    }
  }

  /// <summary>Closes the temporary remoting sessions this command opened.</summary>
  public void Dispose() {
    if (_disposed)
      return;
    _disposed = true;
    _stop.Cancel();

    foreach (var target in _targets.Values) {
      target.Dispose();
      try {
        // Also drop the session from this runspace's session list.
        InvokeCommand.InvokeScript(
          false,
          ScriptBlock.Create(@"param($OwnedSession) Microsoft.PowerShell.Core\Remove-PSSession -Session $OwnedSession -ErrorAction SilentlyContinue"),
          null,
          target.OwnedSession);
      }
      catch (Exception error) when (error is PipelineStoppedException or RuntimeException or InvalidOperationException) {
        // The remote shell is already closed. A stopped pipeline cannot run Remove-PSSession.
      }
    }
    // The token source stays undisposed: abandoned message sends may still observe it.
    _targets.Clear();
    GC.SuppressFinalize(this);
  }

  private void ThrowArgument(string message, string parameterName)
    => ThrowTerminatingError(new ErrorRecord(
      new ArgumentException(message, parameterName), "TerminalSessionsInvalidTarget", ErrorCategory.InvalidArgument, null));
}
