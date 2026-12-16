using System.Collections.Concurrent;
using System.ComponentModel;
using System.Threading.Tasks;

namespace TerminalSessions;

/// <summary>
/// Runs WTS operations against one server. Cmdlets call it directly for local and direct WTS
/// targets, and the remoting transport calls it inside the remote process with a null computer
/// name so the remote host queries itself.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class WtsEndpoint {
  /// <summary>The maximum number of message boxes one call sends at the same time.</summary>
  public const int MaxConcurrentSends = 16;

  /// <summary>Enumerates user sessions. A negative state applies no state filter.</summary>
  public static SessionInfo[] GetSessions(string? computerName, bool simple, bool onlineOnly, int state)
    => GetSessions(computerName, simple, onlineOnly, state, parallel: false);

  /// <summary>Enumerates user sessions and optionally runs detailed lookups concurrently.</summary>
  public static SessionInfo[] GetSessions(string? computerName, bool simple, bool onlineOnly, int state, bool parallel)
    => GetSessions(computerName, simple, onlineOnly, state, parallel, reportFailure: null);

  /// <summary>Returns session rows and any failed lookup messages.</summary>
  public static object[] GetSessionsWithFailures(string? computerName, bool onlineOnly, int state, bool parallel) {
    var failures = new ConcurrentQueue<string>();
    var sessions = GetSessions(computerName, simple: false, onlineOnly, state, parallel, failures.Enqueue);
    return failures.Cast<object>().Concat(sessions).ToArray();
  }

  private static SessionInfo[] GetSessions(
    string? computerName, bool simple, bool onlineOnly, int state, bool parallel, Action<string>? reportFailure) {
    WtsConnectState? filter = state < 0 ? null : (WtsConnectState)state;
    string label = string.IsNullOrEmpty(computerName) ? Environment.MachineName : computerName!;
    return UseServer<SessionInfo[]>(computerName, server => simple
      ? WtsNative.EnumerateSessions<SessionInfo>(server, label, onlineOnly, filter, includeDetails: false)
      : WtsNative.EnumerateSessions<SessionInfoExtra>(server, label, onlineOnly, filter, parallel, reportFailure: reportFailure));
  }

  /// <summary>Returns one <see cref="WTSInfo"/> or <see cref="WtsError"/> per session, in input order.</summary>
  public static object[] GetInfo(string? computerName, uint[] sessionIds)
    => ForEachSession(computerName, sessionIds, (server, id) => WtsNative.WTSQueryWTSINFO(server, id)!);

  /// <summary>Returns one <see cref="ClientInfo"/> or <see cref="WtsError"/> per session, in input order.</summary>
  public static object[] GetClientInfo(string? computerName, uint[] sessionIds)
    => ForEachSession(computerName, sessionIds, (server, id) => WtsNative.WTSQueryClientInfo(server, id));

  /// <summary>Returns one result or <see cref="WtsError"/> per session, in input order.</summary>
  public static object[] Disconnect(string? computerName, uint[] sessionIds, bool wait)
    => ForEachSession(computerName, sessionIds, (server, id) => WtsNative.WTSDisconnectSession(server, id, wait));

  /// <summary>Returns one result or <see cref="WtsError"/> per session, in input order.</summary>
  public static object[] Logoff(string? computerName, uint[] sessionIds, bool wait)
    => ForEachSession(computerName, sessionIds, (server, id) => WtsNative.WTSLogoffSession(server, id, wait));

  /// <summary>Sends one message box and reports failures in the result.</summary>
  public static SendMessageResult SendMessage(
    string? computerName, uint sessionId, string title, string body, MessageBoxType style, int timeout, bool wait) {
    var result = new SendMessageResult {
      ComputerName = string.IsNullOrEmpty(computerName) ? Environment.MachineName : computerName!,
      SessionId = sessionId
    };
    try {
      result.Response = UseServer(computerName, server => WtsNative.SendMessage(server, sessionId, title, body, style, timeout, wait));
      result.Success = true;
    }
    catch (Win32Exception error) {
      result.Error = error.Message;
      result.NativeErrorCode = error.NativeErrorCode;
    }
    return result;
  }

  /// <summary>Sends message boxes in parallel and returns the results in input order.</summary>
  public static SendMessageResult[] SendMessages(
    string? computerName, uint[] sessionIds, string title, string body, MessageBoxType style, int timeout, bool wait) {
    var results = new SendMessageResult[sessionIds.Length];
    var options = new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentSends };
    Parallel.For(0, sessionIds.Length, options, index =>
      results[index] = SendMessage(computerName, sessionIds[index], title, body, style, timeout, wait));
    return results;
  }

  private static T UseServer<T>(string? computerName, Func<IntPtr, T> operation) {
    // The remote endpoint passes no name and uses the current server without an RPC handle.
    if (string.IsNullOrEmpty(computerName))
      return operation(WtsNative.WTS_CURRENT_SERVER_HANDLE);

    IntPtr server = WtsNative.WTSOpenServerEx(computerName!);
    try {
      return operation(server);
    }
    finally {
      WtsNative.WTSCloseServer(server);
    }
  }

  private static object[] ForEachSession(string? computerName, uint[] sessionIds, Func<IntPtr, uint, object> operation)
    => UseServer(computerName, server => {
      var results = new object[sessionIds.Length];
      for (int index = 0; index < sessionIds.Length; index++) {
        uint sessionId = sessionIds[index];
        try {
          results[index] = operation(server, sessionId);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) {
          results[index] = WtsError.From(sessionId, error);
        }
      }
      return results;
    });
}

/// <summary>Describes a WTS call that failed for one session.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class WtsError {
  /// <summary>The session the call targeted.</summary>
  public uint SessionId { get; set; }
  /// <summary>The error message.</summary>
  public string Message { get; set; } = string.Empty;
  /// <summary>The Win32 error code, or 0 when the failure was not a Win32 error.</summary>
  public int NativeErrorCode { get; set; }

  internal static WtsError From(uint sessionId, Exception error) => new() {
    SessionId = sessionId,
    Message = error.Message,
    NativeErrorCode = error is Win32Exception win32 ? win32.NativeErrorCode : 0
  };

  internal Exception ToException()
    => NativeErrorCode != 0 ? new Win32Exception(NativeErrorCode, Message) : new InvalidOperationException(Message);
}
