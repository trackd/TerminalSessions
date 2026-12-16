using System;
using System.Runtime.InteropServices;

// Load wtsapi32.dll only from System32, never from the application or current directory.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace TerminalSessions.Native;

/// <summary>
/// P/Invoke declarations for the Windows Terminal Services (WTS) API. Entry points are bound by
/// exact name, and wtsapi32.dll is loaded only from System32.
/// </summary>
internal static class WtsInterop {
  private const string Wtsapi32 = "wtsapi32.dll";

  /// <summary>
  /// Closes an open handle to a terminal server.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtscloseserver
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true)]
  internal static extern void WTSCloseServer(IntPtr hServer);

  /// <summary>
  /// Enumerates the sessions on a terminal server.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsenumeratesessionsexw
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  internal static extern bool WTSEnumerateSessionsExW(
    IntPtr hServer,
    ref int pLevel,
    int Filter,
    out IntPtr ppSessionInfo,
    out int pCount);

  /// <summary>
  /// Frees memory that WTSEnumerateSessionsExW allocated.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsfreememoryexw
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  internal static extern bool WTSFreeMemoryExW(int WTSTypeClass, IntPtr pMemory, int NumberOfEntries);

  /// <summary>
  /// Frees memory that WTSQuerySessionInformationW allocated.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsfreememory
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true)]
  internal static extern void WTSFreeMemory(IntPtr memory);

  /// <summary>
  /// Opens a handle to a terminal server.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsopenserverexw
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
  internal static extern IntPtr WTSOpenServerExW(string pServerName);

  /// <summary>
  /// Logs off a session.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtslogoffsession
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  internal static extern bool WTSLogoffSession(IntPtr hServer, uint SessionId, [MarshalAs(UnmanagedType.Bool)] bool bWait);

  /// <summary>
  /// Retrieves one information class for a session. Free the buffer with WTSFreeMemory.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsquerysessioninformationw
  /// </summary>
  [DllImport(Wtsapi32, EntryPoint = "WTSQuerySessionInformationW", ExactSpelling = true, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  internal static extern bool WTSQuerySessionInformation(
    IntPtr hServer,
    uint sessionId,
    WTS_INFO_CLASS wtsInfoClass,
    out IntPtr ppBuffer,
    out uint pBytesReturned);

  /// <summary>
  /// Shows a message box in a session.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtssendmessagew
  /// </summary>
  [DllImport(Wtsapi32, EntryPoint = "WTSSendMessageW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  internal static extern bool WTSSendMessage(
    IntPtr hServer,
    uint SessionId,
    string pTitle,
    int TitleLength,
    string pMessage,
    int MessageLength,
    MessageBoxType style,
    int Timeout,
    out MessageBoxResult response,
    [MarshalAs(UnmanagedType.Bool)] bool bWait);

  /// <summary>
  /// Disconnects a session.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsdisconnectsession
  /// </summary>
  [DllImport(Wtsapi32, ExactSpelling = true, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  internal static extern bool WTSDisconnectSession(IntPtr hServer, uint SessionId, [MarshalAs(UnmanagedType.Bool)] bool bWait);
}
