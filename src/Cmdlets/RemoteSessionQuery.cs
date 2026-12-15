using System.IO;
using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace TerminalSessions.Cmdlets;

internal static class RemoteSessionQuery
{
  private const string AssemblyRequired = "TerminalSessions.AssemblyRequired";

  private static readonly Guid ModuleId = typeof(WtsNative).Module.ModuleVersionId;
  private static readonly Lazy<byte[]> AssemblyBytes = new(() =>
    File.ReadAllBytes(typeof(WtsNative).Assembly.Location));

  private const string QueryScript = """
    param([guid]$ModuleId, [byte[]]$AssemblyBytes, [bool]$Simple, [bool]$OnlineOnly, $State)

    if ($ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage') {
        throw 'The PowerShell endpoint must allow FullLanguage to load the TerminalSessions query code.'
    }

    $assembly = $null
    foreach ($candidate in [AppDomain]::CurrentDomain.GetAssemblies()) {
        if (-not $candidate.IsDynamic -and $candidate.ManifestModule.ModuleVersionId -eq $ModuleId) {
            $assembly = $candidate
            break
        }
    }

    if ($null -eq $assembly) {
        if ($null -eq $AssemblyBytes -or $AssemblyBytes.Length -eq 0) {
            'TerminalSessions.AssemblyRequired'
            return
        }

        $assembly = [Reflection.Assembly]::Load($AssemblyBytes)
        if ($assembly.ManifestModule.ModuleVersionId -ne $ModuleId) {
            throw 'The TerminalSessions DLL on disk differs from the loaded build. Reimport it in a fresh PowerShell process.'
        }
    }

    $native = $assembly.GetType('TerminalSessions.WtsNative', $true)
    $server = $native::WTS_CURRENT_SERVER_HANDLE
    $sessions = if ($Simple) {
        $native::WTSEnumerateSessionsExtra($server, $env:COMPUTERNAME, $OnlineOnly, $State)
    }
    else {
        $native::WTSEnumerateSessionsWithDetails($server, $env:COMPUTERNAME, $OnlineOnly, $State)
    }

    $sessions | Select-Object SessionId, SessionName, UserName, DomainName, ClientName, IdleTime, LogonTime,
        @{ Name = 'State'; Expression = { [int]$_.State } }
    """;

  private const string InvokeRemoteScript = """
    param($ComputerName, $Credential, $Session, $Query, $ModuleId, $AssemblyBytes, $Simple, $OnlineOnly, $State)

    $remoteParameters = @{
        ScriptBlock  = $Query
        ArgumentList = @($ModuleId, $AssemblyBytes, $Simple, $OnlineOnly, $State)
        ErrorAction  = 'Stop'
    }
    if ($null -ne $Session) {
        $remoteParameters.Session = $Session
    }
    else {
        $remoteParameters.ComputerName = $ComputerName
        $remoteParameters.Credential = $Credential
    }
    Microsoft.PowerShell.Core\Invoke-Command @remoteParameters
    """;

  internal static IEnumerable<SessionInfo> GetSessions(
    CommandInvocationIntrinsics invocation,
    string computerName,
    PSCredential? credential,
    PSSession? session,
    bool simple,
    bool onlineOnly,
    WtsConnectState? state)
  {
    if (credential is not null && string.IsNullOrWhiteSpace(credential.UserName))
      throw new ArgumentException("Supply a credential with a user name.", nameof(credential));

    var query = ScriptBlock.Create(QueryScript);
    var invoke = ScriptBlock.Create(InvokeRemoteScript);

    System.Collections.ObjectModel.Collection<PSObject> InvokeQuery(byte[]? assemblyBytes) =>
      invocation.InvokeScript(true, invoke, null, computerName, credential, session, query, ModuleId, assemblyBytes, simple, onlineOnly, (int?)state);

    // One-off connections only get one invocation. Reused sessions ask for the DLL on a cache miss.
    var records = InvokeQuery(session is null ? AssemblyBytes.Value : null);
    if (session is not null && records.Count == 1 && records[0].BaseObject is string status && status == AssemblyRequired)
      records = InvokeQuery(AssemblyBytes.Value);

    foreach (PSObject record in records)
    {
      SessionInfo result = simple
        ? new SessionInfo()
        : new SessionInfoExtra
        {
          IdleTime = Read<TimeSpan?>(record, nameof(SessionInfoExtra.IdleTime)),
          LogonTime = Read<DateTime?>(record, nameof(SessionInfoExtra.LogonTime))
        };

      // Keep the address the caller supplied so later cmdlets target the same host.
      result.ComputerName = computerName;
      result.SessionId = Read<uint>(record, nameof(SessionInfo.SessionId));
      result.State = (WtsConnectState)Read<int>(record, nameof(SessionInfo.State));
      result.SessionName = Read<string>(record, nameof(SessionInfo.SessionName));
      result.UserName = Read<string>(record, nameof(SessionInfo.UserName));
      result.DomainName = Read<string>(record, nameof(SessionInfo.DomainName));
      result.ClientName = Read<string?>(record, nameof(SessionInfo.ClientName));
      yield return result;
    }
  }

  private static T Read<T>(PSObject record, string propertyName)
  {
    var property = record.Properties[propertyName]
      ?? throw new InvalidOperationException($"Remote WTS result is missing '{propertyName}'.");
    return property.Value is null ? default! : LanguagePrimitives.ConvertTo<T>(property.Value);
  }
}
