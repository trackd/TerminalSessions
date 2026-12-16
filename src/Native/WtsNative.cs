using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using TerminalSessions.Native;
using static TerminalSessions.Native.WtsStructures;

namespace TerminalSessions;

/// <summary>
/// Managed access to the Windows Terminal Services (WTS) API.
/// </summary>
public static class WtsNative {
  /// <summary>Represents the local terminal server handle.</summary>
  public static readonly IntPtr WTS_CURRENT_SERVER_HANDLE = IntPtr.Zero;

  /// <summary>Constant representing any session ID.</summary>
  public const uint WTS_ANY_SESSION = 0xFFFFFFFF;

  private const int MaxConcurrentQueries = 4;

  #region Server Connection Management

  /// <summary>Opens a handle to the specified terminal server.</summary>
  /// <exception cref="Win32Exception">Thrown when unable to open the server connection.</exception>
  public static IntPtr WTSOpenServerEx(string serverName) {
    IntPtr handle = WtsInterop.WTSOpenServerExW(serverName);
    if (handle == IntPtr.Zero)
      throw new Win32Exception(Marshal.GetLastWin32Error());
    return handle;
  }

  /// <summary>Closes an open handle to a terminal server.</summary>
  public static void WTSCloseServer(IntPtr hServer) => WtsInterop.WTSCloseServer(hServer);

  /// <summary>Logs off a session.</summary>
  /// <returns>True if the call succeeded.</returns>
  public static bool WTSLogoffSession(IntPtr hServer, uint SessionId, bool bWait)
    => WtsInterop.WTSLogoffSession(hServer, SessionId, bWait);

  #endregion

  #region Session Enumeration

  /// <summary>Enumerates user sessions without idle and logon times.</summary>
  public static SessionInfo[] WTSEnumerateSessionsExtra(IntPtr serverHandle, string serverName)
    => WTSEnumerateSessionsExtra(serverHandle, serverName, onlineOnly: false, state: null);

  /// <summary>Enumerates matching user sessions without idle and logon times.</summary>
  public static SessionInfo[] WTSEnumerateSessionsExtra(
    IntPtr serverHandle, string serverName, bool onlineOnly, WtsConnectState? state)
    => EnumerateSessions<SessionInfo>(serverHandle, serverName, onlineOnly, state);

  /// <summary>Enumerates user sessions with idle and logon times.</summary>
  public static SessionInfoExtra[] WTSEnumerateSessionsWithDetails(IntPtr serverHandle, string serverName)
    => WTSEnumerateSessionsWithDetails(serverHandle, serverName, onlineOnly: false, state: null);

  /// <summary>Enumerates matching user sessions with idle and logon times.</summary>
  public static SessionInfoExtra[] WTSEnumerateSessionsWithDetails(
    IntPtr serverHandle, string serverName, bool onlineOnly, WtsConnectState? state)
    => EnumerateSessions<SessionInfoExtra>(serverHandle, serverName, onlineOnly, state);

  internal static TSession[] EnumerateSessions<TSession>(
    IntPtr serverHandle, string serverName, bool onlineOnly, WtsConnectState? state,
    bool parallel = false, bool includeDetails = true, Action<string>? reportFailure = null)
    where TSession : SessionInfo, new() {
    int level = 1;
    if (!WtsInterop.WTSEnumerateSessionsExW(serverHandle, ref level, 0, out IntPtr rawInfo, out int count))
      throw new Win32Exception(Marshal.GetLastWin32Error());

    TSession[] sessions;
    try {
      if (level != 1)
        throw new InvalidOperationException($"Expected level 1 but got level {level}.");
      if (rawInfo == IntPtr.Zero || count == 0)
        return [];

      // Filter on the native fields first so skipped sessions allocate nothing.
      var matches = new int[count];
      int matched = 0;
      for (int index = 0; index < count; index++) {
        IntPtr entry = IntPtr.Add(rawInfo, index * SessionInfo1.Size);
        var sessionState = (WtsConnectState)Marshal.ReadInt32(entry, SessionInfo1.State);
        if (Marshal.ReadIntPtr(entry, SessionInfo1.UserName) == IntPtr.Zero ||
            (onlineOnly && sessionState == WtsConnectState.Disconnected) ||
            (state.HasValue && sessionState != state.Value))
          continue;
        matches[matched++] = index;
      }

      sessions = new TSession[matched];
      for (int index = 0; index < matched; index++) {
        IntPtr entry = IntPtr.Add(rawInfo, matches[index] * SessionInfo1.Size);
        sessions[index] = new TSession {
          SessionId = (uint)Marshal.ReadInt32(entry, SessionInfo1.SessionId),
          State = (WtsConnectState)Marshal.ReadInt32(entry, SessionInfo1.State),
          SessionName = WtsHelpers.ReadString(Marshal.ReadIntPtr(entry, SessionInfo1.SessionName)),
          UserName = WtsHelpers.ReadString(Marshal.ReadIntPtr(entry, SessionInfo1.UserName)),
          DomainName = WtsHelpers.ReadString(Marshal.ReadIntPtr(entry, SessionInfo1.DomainName)),
          ComputerName = serverName
        };
      }
    }
    finally {
      if (rawInfo != IntPtr.Zero)
        WtsInterop.WTSFreeMemoryExW((int)WTS_TYPE_CLASS.WTSTypeSessionInfoLevel1, rawInfo, count);
    }

    // The basic cmdlet query only needs the enumeration.
    if (!includeDetails)
      return sessions;

    if (parallel && sessions.Length > 1 && serverHandle != WTS_CURRENT_SERVER_HANDLE) {
      var options = new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentQueries };
      Parallel.For(0, sessions.Length, options, index => AddSessionDetails(serverHandle, sessions[index], reportFailure));
      return sessions;
    }

    foreach (var session in sessions)
      AddSessionDetails(serverHandle, session, reportFailure);

    return sessions;
  }

  private static void AddSessionDetails(IntPtr serverHandle, SessionInfo session, Action<string>? reportFailure) {
    if (session is SessionInfoExtra detailed) {
      IntPtr buffer = IntPtr.Zero;
      try {
        // Read only the three times. The session may have ended since enumeration.
        if (TryQuery(serverHandle, session.SessionId, WTS_INFO_CLASS.WTSSessionInfo, WtsInfo.Size, out buffer, out _, reportFailure)) {
          long logon = Marshal.ReadInt64(buffer, WtsInfo.LogonTime);
          detailed.LogonTime = WtsHelpers.ConvertFileTimeToLocal(logon);
          detailed.IdleTime = WtsHelpers.GetIdleTime(
            Marshal.ReadInt64(buffer, WtsInfo.LastInputTime),
            Marshal.ReadInt64(buffer, WtsInfo.CurrentTime));
        }
      }
      finally {
        Free(buffer);
      }
    }

    if (WtsHelpers.ShouldQueryClientName(session.State, session.SessionName))
      session.ClientName = QuerySessionInfoString(serverHandle, session.SessionId, WTS_INFO_CLASS.WTSClientName, reportFailure);
  }

  #endregion

  #region Session Information Queries

  /// <summary>Queries client information for a session.</summary>
  /// <exception cref="Win32Exception">Thrown when the query fails.</exception>
  public static ClientInfo WTSQueryClientInfo(IntPtr hServer, uint sessionId) {
    IntPtr buffer = Query(hServer, sessionId, WTS_INFO_CLASS.WTSClientInfo, WtsClient.Size, "WTSCLIENTW");
    ClientInfo info;
    try {
      var family = (AddressFamily)Marshal.ReadInt32(buffer, WtsClient.ClientAddressFamily);
      info = new ClientInfo {
        SessionId = sessionId,
        ClientName = WtsHelpers.ReadFixedString(buffer, WtsClient.ClientName, WtsClient.ClientNameLength),
        Domain = WtsHelpers.ReadFixedString(buffer, WtsClient.Domain, WtsClient.DomainLength),
        UserName = WtsHelpers.ReadFixedString(buffer, WtsClient.UserName, WtsClient.UserNameLength),
        WorkDirectory = WtsHelpers.ReadFixedString(buffer, WtsClient.WorkDirectory, WtsClient.PathLength),
        InitialProgram = WtsHelpers.ReadFixedString(buffer, WtsClient.InitialProgram, WtsClient.PathLength),
        EncryptionLevel = Marshal.ReadByte(buffer, WtsClient.EncryptionLevel),
        ClientAddressFamily = family,
        // The text form is only a fallback; WTSClientAddress below is the documented source.
        ClientAddress = WtsHelpers.ParseAddressText(
          WtsHelpers.ReadFixedString(buffer, WtsClient.ClientAddress, WtsClient.ClientAddressLength)),
        HRes = (ushort)Marshal.ReadInt16(buffer, WtsClient.HRes),
        VRes = (ushort)Marshal.ReadInt16(buffer, WtsClient.VRes),
        ColorDepth = (ushort)Marshal.ReadInt16(buffer, WtsClient.ColorDepth),
        ClientDirectory = WtsHelpers.ReadFixedString(buffer, WtsClient.ClientDirectory, WtsClient.PathLength),
        ClientBuildNumber = (uint)Marshal.ReadInt32(buffer, WtsClient.ClientBuildNumber),
        ClientHardwareId = (uint)Marshal.ReadInt32(buffer, WtsClient.ClientHardwareId),
        ClientProductId = (ushort)Marshal.ReadInt16(buffer, WtsClient.ClientProductId),
        OutBufCountHost = (ushort)Marshal.ReadInt16(buffer, WtsClient.OutBufCountHost),
        OutBufCountClient = (ushort)Marshal.ReadInt16(buffer, WtsClient.OutBufCountClient),
        OutBufLength = (ushort)Marshal.ReadInt16(buffer, WtsClient.OutBufLength),
        DeviceId = WtsHelpers.ReadFixedString(buffer, WtsClient.DeviceId, WtsClient.PathLength)
      };
    }
    finally {
      Free(buffer);
    }

    // WTSCLIENTW does not reliably carry the address in a documented binary form.
    IntPtr address = IntPtr.Zero;
    try {
      if (TryQuery(hServer, sessionId, WTS_INFO_CLASS.WTSClientAddress, ClientAddress.Size, out address, out _, reportFailure: null)) {
        var addressFamily = (AddressFamily)Marshal.ReadInt32(address, ClientAddress.AddressFamily);
        byte[] bytes = new byte[ClientAddress.AddressLength];
        Marshal.Copy(IntPtr.Add(address, ClientAddress.Address), bytes, 0, bytes.Length);
        info.ClientAddressFamily = addressFamily;
        info.ClientAddress = WtsHelpers.DecodeClientAddress(bytes, addressFamily);
      }
    }
    finally {
      Free(address);
    }

    return info;
  }

  /// <summary>Queries detailed session information including timing and statistics.</summary>
  /// <exception cref="Win32Exception">Thrown when the query fails.</exception>
  public static WTSInfo? WTSQueryWTSINFO(IntPtr hServer, uint sessionId) {
    IntPtr buffer = Query(hServer, sessionId, WTS_INFO_CLASS.WTSSessionInfo, WtsInfo.Size, "WTSINFOW");
    try {
      var state = (WtsConnectState)Marshal.ReadInt32(buffer, WtsInfo.State);
      return new WTSInfo {
        State = state,
        SessionId = (uint)Marshal.ReadInt32(buffer, WtsInfo.SessionId),
        IncomingBytes = (uint)Marshal.ReadInt32(buffer, WtsInfo.IncomingBytes),
        OutgoingBytes = (uint)Marshal.ReadInt32(buffer, WtsInfo.OutgoingBytes),
        IncomingFrames = (uint)Marshal.ReadInt32(buffer, WtsInfo.IncomingFrames),
        OutgoingFrames = (uint)Marshal.ReadInt32(buffer, WtsInfo.OutgoingFrames),
        IncomingCompressedBytes = (uint)Marshal.ReadInt32(buffer, WtsInfo.IncomingCompressedBytes),
        OutgoingCompressedBy = (uint)Marshal.ReadInt32(buffer, WtsInfo.OutgoingCompressedBytes),
        WinStationName = WtsHelpers.ReadFixedString(buffer, WtsInfo.WinStationName, WtsInfo.WinStationNameLength),
        Domain = WtsHelpers.ReadFixedString(buffer, WtsInfo.Domain, WtsInfo.DomainLength),
        UserName = WtsHelpers.ReadFixedString(buffer, WtsInfo.UserName, WtsInfo.UserNameLength),
        ConnectTime = WtsHelpers.ConvertFileTimeToLocal(Marshal.ReadInt64(buffer, WtsInfo.ConnectTime)),
        DisconnectTime = state == WtsConnectState.Disconnected
          ? WtsHelpers.ConvertFileTimeToLocal(Marshal.ReadInt64(buffer, WtsInfo.DisconnectTime))
          : null,
        LastInputTime = WtsHelpers.ConvertFileTimeToLocal(Marshal.ReadInt64(buffer, WtsInfo.LastInputTime)),
        LogonTime = WtsHelpers.ConvertFileTimeToLocal(Marshal.ReadInt64(buffer, WtsInfo.LogonTime)),
        CurrentTime = WtsHelpers.ConvertFileTimeToLocal(Marshal.ReadInt64(buffer, WtsInfo.CurrentTime))
      };
    }
    finally {
      Free(buffer);
    }
  }

  /// <summary>Queries a string information class for a session.</summary>
  /// <returns>The string value, or null if the query fails.</returns>
  public static string? QuerySessionInfoString(IntPtr hServer, uint sessionId, WTS_INFO_CLASS wtsInfoClass)
    => QuerySessionInfoString(hServer, sessionId, wtsInfoClass, reportFailure: null);

  private static string? QuerySessionInfoString(
    IntPtr hServer, uint sessionId, WTS_INFO_CLASS infoClass, Action<string>? reportFailure) {
    bool valid = TryQuery(hServer, sessionId, infoClass, sizeof(char), out IntPtr buffer, out uint bytesReturned, reportFailure);
    try {
      if (!valid)
        return null;

      if (bytesReturned % sizeof(char) != 0) {
        reportFailure?.Invoke($"{infoClass} for session {sessionId} returned an invalid UTF-16 buffer ({bytesReturned} bytes).");
        return null;
      }

      // The buffer includes the terminator. Stop at the first NUL within the returned size.
      return WtsHelpers.ReadFixedString(buffer, 0, checked((int)(bytesReturned / sizeof(char))));
    }
    finally {
      Free(buffer);
    }
  }

  private static IntPtr Query(IntPtr hServer, uint sessionId, WTS_INFO_CLASS infoClass, int minimumSize, string structureName) {
    if (!WtsInterop.WTSQuerySessionInformation(hServer, sessionId, infoClass, out IntPtr buffer, out uint bytesReturned))
      throw new Win32Exception(Marshal.GetLastWin32Error());
    if (buffer == IntPtr.Zero || bytesReturned < minimumSize) {
      Free(buffer);
      throw new InvalidOperationException($"WTS returned an incomplete {structureName} buffer.");
    }
    return buffer;
  }

  private static bool TryQuery(
    IntPtr hServer, uint sessionId, WTS_INFO_CLASS infoClass, int minimumSize, out IntPtr buffer,
    out uint bytesReturned, Action<string>? reportFailure) {
    long started = reportFailure is null ? 0 : Stopwatch.GetTimestamp();
    if (!WtsInterop.WTSQuerySessionInformation(hServer, sessionId, infoClass, out buffer, out bytesReturned)) {
      if (reportFailure is not null) {
        int error = Marshal.GetLastWin32Error();
        double elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        reportFailure(FormattableString.Invariant(
          $"{infoClass} for session {sessionId} failed after {elapsedMs:F3} ms (Win32 {error}: {new Win32Exception(error).Message})."));
      }
      buffer = IntPtr.Zero;
      return false;
    }

    if (buffer != IntPtr.Zero && bytesReturned >= minimumSize)
      return true;

    reportFailure?.Invoke($"{infoClass} for session {sessionId} returned an invalid buffer (pointer present: {buffer != IntPtr.Zero}, {bytesReturned} bytes, expected at least {minimumSize}).");
    return false;
  }

  private static void Free(IntPtr buffer) {
    if (buffer != IntPtr.Zero)
      WtsInterop.WTSFreeMemory(buffer);
  }

  #endregion

  #region Session Actions

  /// <summary>Disconnects a session on the named server and waits for the disconnect.</summary>
  /// <exception cref="Win32Exception">Thrown when the call fails.</exception>
  public static bool DisconnectSession(string serverName, uint sessionId) {
    IntPtr server = WTSOpenServerEx(serverName);
    try {
      return WTSDisconnectSession(server, sessionId, true);
    }
    finally {
      WTSCloseServer(server);
    }
  }

  /// <summary>Disconnects a session.</summary>
  /// <exception cref="Win32Exception">Thrown when the call fails.</exception>
  public static bool WTSDisconnectSession(IntPtr hServer, uint SessionId, bool bWait) {
    if (!WtsInterop.WTSDisconnectSession(hServer, SessionId, bWait))
      throw new Win32Exception(Marshal.GetLastWin32Error());
    return true;
  }

  /// <summary>Shows a message box in a session and returns the response.</summary>
  /// <param name="hServer">The server handle.</param>
  /// <param name="sessionId">The session to show the message in.</param>
  /// <param name="messageTitle">The message box title.</param>
  /// <param name="messageBody">The message box body.</param>
  /// <param name="type">The buttons and icon.</param>
  /// <param name="timeout">Seconds to wait for a response; 0 waits indefinitely.</param>
  /// <param name="wait">Whether to wait for the response.</param>
  /// <exception cref="Win32Exception">Thrown when the call fails.</exception>
  public static MessageBoxResult SendMessage(
    IntPtr hServer,
    uint sessionId,
    string messageTitle,
    string messageBody,
    MessageBoxType type,
    int timeout = 0,
    bool wait = true) {
    messageTitle ??= string.Empty;
    messageBody ??= string.Empty;
    // The lengths are in bytes.
    bool success = WtsInterop.WTSSendMessage(
      hServer,
      sessionId,
      messageTitle,
      messageTitle.Length * sizeof(char),
      messageBody,
      messageBody.Length * sizeof(char),
      type,
      timeout,
      out MessageBoxResult response,
      wait);
    if (!success)
      throw new Win32Exception(Marshal.GetLastWin32Error());
    return response;
  }

  /// <summary>Submits a message without waiting for a response.</summary>
  public static (bool, int) SendMessage(string serverName, uint sessionId, string messageTitle, string messageBody) {
    IntPtr server = WTSOpenServerEx(serverName);
    try {
      var response = SendMessage(server, sessionId, messageTitle, messageBody, MessageBoxType.BUTTON_OK, wait: false);
      return (true, (int)response);
    }
    finally {
      WTSCloseServer(server);
    }
  }

  /// <summary>Sends a message and optionally waits for a response.</summary>
  /// <returns>The response, or <see cref="MessageBoxResult.Failed"/> when the call fails.</returns>
  public static MessageBoxResult SendMessage(
    string serverName,
    uint sessionId,
    string messageTitle,
    string messageBody,
    MessageBoxType type,
    int timeout = 0,
    bool wait = true) {
    IntPtr server = WTSOpenServerEx(serverName);
    try {
      return SendMessage(server, sessionId, messageTitle, messageBody, type, timeout, wait);
    }
    catch (Win32Exception) {
      return MessageBoxResult.Failed;
    }
    finally {
      WTSCloseServer(server);
    }
  }

  #endregion
}
