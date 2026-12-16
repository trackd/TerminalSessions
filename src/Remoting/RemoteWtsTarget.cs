using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Net;
using System.Reflection;

namespace TerminalSessions.Remoting;

/// <summary>
/// Runs <see cref="WtsEndpoint"/> calls in a PowerShell remoting runspace. The target loads this
/// assembly once per runspace and then calls the endpoint in place, which is the only way to run
/// the WTS P/Invoke code under an alternate credential.
/// </summary>
internal sealed class RemoteWtsTarget : IDisposable {
  private const string AssemblyRequired = "TerminalSessions.AssemblyRequired";
  private static readonly string EndpointName = typeof(WtsEndpoint).AssemblyQualifiedName!;
  private static readonly Guid ModuleId = typeof(WtsEndpoint).Module.ModuleVersionId;
  private static readonly Lazy<byte[]> AssemblyBytes = new(() => File.ReadAllBytes(typeof(WtsEndpoint).Assembly.Location));

  // Normal calls resolve the loaded type directly. The module ID fallback also finds an
  // assembly loaded from bytes, and a newer build loaded into a long-lived runspace.
  private const string Script = """
    param([string]$EndpointName, [guid]$ModuleId, [byte[]]$AssemblyBytes, [string]$Operation, [hashtable]$Arguments)
    if ($ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage') {
        throw 'The PowerShell endpoint must allow FullLanguage to run the TerminalSessions WTS calls.'
    }
    $endpoint = [Type]::GetType($EndpointName, $false)
    if ($null -eq $endpoint -or $endpoint.Module.ModuleVersionId -ne $ModuleId) {
        $endpoint = $null
        foreach ($assembly in [AppDomain]::CurrentDomain.GetAssemblies()) {
            if (-not $assembly.IsDynamic -and $assembly.ManifestModule.ModuleVersionId -eq $ModuleId) {
                $endpoint = $assembly.GetType('TerminalSessions.WtsEndpoint', $true)
                break
            }
        }
    }
    if ($null -eq $endpoint) {
        if ($null -eq $AssemblyBytes) { return 'TerminalSessions.AssemblyRequired' }
        $assembly = [Reflection.Assembly]::Load($AssemblyBytes)
        if ($assembly.ManifestModule.ModuleVersionId -ne $ModuleId) {
            throw 'The TerminalSessions DLL on disk differs from the loaded build. Reimport it in a fresh PowerShell process.'
        }
        $endpoint = $assembly.GetType('TerminalSessions.WtsEndpoint', $true)
    }
    switch ($Operation) {
        Sessions {
          if ($Arguments.ReportFailures) {
            $endpoint::GetSessionsWithFailures($null, $Arguments.OnlineOnly, $Arguments.State, $false)
          }
          else {
            $endpoint::GetSessions($null, $Arguments.Simple, $Arguments.OnlineOnly, $Arguments.State)
          }
        }
        Info { $endpoint::GetInfo($null, [uint32[]]$Arguments.SessionId) }
        Client { $endpoint::GetClientInfo($null, [uint32[]]$Arguments.SessionId) }
        Disconnect { $endpoint::Disconnect($null, [uint32[]]$Arguments.SessionId, $Arguments.Wait) }
        Logoff { $endpoint::Logoff($null, [uint32[]]$Arguments.SessionId, $Arguments.Wait) }
        Message {
            $endpoint::SendMessages($null, [uint32[]]$Arguments.SessionId, $Arguments.Title, $Arguments.Body,
                $Arguments.Style, $Arguments.Timeout, $Arguments.Wait)
        }
        default { throw "Unknown TerminalSessions operation '$Operation'." }
    }
    """;

  /// <summary>The default limit for one remote request.</summary>
  internal const int DefaultTimeoutSeconds = 60;

  private readonly Runspace _runspace;
  private readonly PSSession? _ownedSession;
  private bool _deployed;

  private RemoteWtsTarget(Runspace runspace, string computerName, PSSession? ownedSession) {
    _runspace = runspace;
    ComputerName = computerName;
    _ownedSession = ownedSession;
  }

  /// <summary>The name the caller used for the target.</summary>
  internal string ComputerName { get; }

  /// <summary>The temporary session this target opened, if any.</summary>
  internal PSSession? OwnedSession => _ownedSession;

  /// <summary>Uses a session the caller owns and keeps open.</summary>
  internal static RemoteWtsTarget FromSession(PSSession session)
    => new(session.Runspace, session.ComputerName, ownedSession: null);

  /// <summary>Opens a temporary session that <see cref="Dispose"/> removes.</summary>
  internal static RemoteWtsTarget Open(
    CommandInvocationIntrinsics invocation, string computerName, PSCredential? credential, string? configurationName) {
    var options = new Hashtable {
      ["ComputerName"] = computerName,
      ["ErrorAction"] = "Stop"
    };
    if (credential is not null)
      options["Credential"] = credential;
    if (!string.IsNullOrEmpty(configurationName))
      options["ConfigurationName"] = configurationName;

    var result = invocation.InvokeScript(false, ScriptBlock.Create("""
      param($SessionOptions)
      Microsoft.PowerShell.Core\New-PSSession @SessionOptions
      """), null, options);
    var session = (PSSession)result[0].BaseObject;
    return new RemoteWtsTarget(session.Runspace, computerName, session);
  }

  /// <summary>Runs one endpoint operation and returns its output records.</summary>
  internal IList<PSObject> Invoke(string operation, Hashtable arguments, int timeoutSeconds, CancellationToken token) {
    // A temporary session never has the assembly, so it gets the bytes on the first call.
    // A caller's session may already have it from an earlier command, so ask first.
    bool sendAssembly = !_deployed && _ownedSession is not null;
    var output = InvokeScript(operation, arguments, sendAssembly, timeoutSeconds, token);
    if (!_deployed && !sendAssembly && output.Count == 1 && output[0]?.BaseObject is string status && status == AssemblyRequired)
      output = InvokeScript(operation, arguments, sendAssembly: true, timeoutSeconds, token);

    _deployed = true;
    return output;
  }

  private IList<PSObject> InvokeScript(
    string operation, Hashtable arguments, bool sendAssembly, int timeoutSeconds, CancellationToken token) {
    token.ThrowIfCancellationRequested();
    if (_runspace.RunspaceStateInfo.State != RunspaceState.Opened)
      throw new InvalidOperationException($"The remote session to {ComputerName} is not open.");
    if (_runspace.RunspaceAvailability != RunspaceAvailability.Available)
      throw new InvalidOperationException($"The remote session to {ComputerName} is busy. Use a session that is not running another command.");

    using var shell = PowerShell.Create();
    shell.Runspace = _runspace;
    shell.AddScript(Script, useLocalScope: true)
      .AddArgument(EndpointName)
      .AddArgument(ModuleId)
      .AddArgument(sendAssembly ? AssemblyBytes.Value : null)
      .AddArgument(operation)
      .AddArgument(arguments);

    var pending = shell.BeginInvoke();
    var elapsed = Stopwatch.StartNew();
    while (!pending.AsyncWaitHandle.WaitOne(50)) {
      if (token.IsCancellationRequested || elapsed.Elapsed.TotalSeconds >= timeoutSeconds) {
        shell.BeginStop(null, null);
        token.ThrowIfCancellationRequested();
        throw new TimeoutException($"The remote request to {ComputerName} exceeded {timeoutSeconds} seconds.");
      }
    }

    token.ThrowIfCancellationRequested();
    var output = shell.EndInvoke(pending);
    if (shell.HadErrors && shell.Streams.Error.Count > 0) {
      var error = shell.Streams.Error[0];
      throw new InvalidOperationException($"{ComputerName}: {error}", error.Exception);
    }
    return output;
  }

  /// <summary>Converts a remote record into a local object of the requested type.</summary>
  internal static T Rehydrate<T>(PSObject record) where T : new() {
    if (record.BaseObject is T local)
      return local;

    var result = new T();
    foreach (var (property, target) in SettableProperties<T>.All) {
      object? value = record.Properties[property.Name]?.Value;
      if (value is null)
        continue;
      // Primitives such as uint, string and DateTime arrive with their own type.
      property.SetValue(result, target.IsInstanceOfType(value) ? value : ConvertValue(value, target));
    }
    return result;
  }

  // Reflected once per type rather than once per record.
  private static class SettableProperties<T> {
    internal static readonly (PropertyInfo Property, Type Target)[] All = [.. typeof(T)
      .GetProperties(BindingFlags.Public | BindingFlags.Instance)
      .Where(property => property.GetSetMethod() is not null)
      .Select(property => (property, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType))];
  }

  /// <summary>Returns the error a remote endpoint reported for one session, if any.</summary>
  internal static WtsError? AsError(PSObject record) {
    if (record.BaseObject is WtsError local)
      return local;
    foreach (string typeName in record.TypeNames) {
      if (typeName.EndsWith("TerminalSessions.WtsError", StringComparison.Ordinal))
        return Rehydrate<WtsError>(record);
    }
    return null;
  }

  private static object? ConvertValue(object value, Type target) {
    // Remoting does not rehydrate IPAddress, but its text form round-trips.
    if (target == typeof(IPAddress))
      return IPAddress.TryParse(value.ToString(), out var address) ? address : null;
    return LanguagePrimitives.ConvertTo(value, target, CultureInfo.InvariantCulture);
  }

  /// <summary>Closes a temporary session. A caller's session stays open.</summary>
  public void Dispose() {
    if (_ownedSession is null)
      return;
    // A stopped pipeline cannot run Remove-PSSession, so close the remote shell directly.
    _ownedSession.Runspace.Dispose();
  }
}
