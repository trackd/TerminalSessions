using System.Runtime.InteropServices;

namespace TerminalSessions.Native;

/// <summary>
/// Native layouts for the WTS API. Buffers with inline text are read in place at fixed offsets,
/// so only the strings a caller keeps are allocated.
/// </summary>
internal static class WtsStructures {
  /// <summary>
  /// WTS_SESSION_INFO_1W with its string pointers left unmarshaled.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ns-wtsapi32-wts_session_info_1w
  /// </summary>
  [StructLayout(LayoutKind.Sequential)]
  internal struct WTS_SESSION_INFO_1W {
    public uint ExecEnvId;
    public WtsConnectState State;
    public uint SessionId;
    public IntPtr pSessionName;
    public IntPtr pHostName;
    public IntPtr pUserName;
    public IntPtr pDomainName;
    public IntPtr pFarmName;
  }

  /// <summary>Field offsets of WTS_SESSION_INFO_1W for the current pointer size.</summary>
  internal static class SessionInfo1 {
    internal static readonly int Size = Marshal.SizeOf<WTS_SESSION_INFO_1W>();
    internal static readonly int State = (int)Marshal.OffsetOf<WTS_SESSION_INFO_1W>(nameof(WTS_SESSION_INFO_1W.State));
    internal static readonly int SessionId = (int)Marshal.OffsetOf<WTS_SESSION_INFO_1W>(nameof(WTS_SESSION_INFO_1W.SessionId));
    internal static readonly int SessionName = (int)Marshal.OffsetOf<WTS_SESSION_INFO_1W>(nameof(WTS_SESSION_INFO_1W.pSessionName));
    internal static readonly int UserName = (int)Marshal.OffsetOf<WTS_SESSION_INFO_1W>(nameof(WTS_SESSION_INFO_1W.pUserName));
    internal static readonly int DomainName = (int)Marshal.OffsetOf<WTS_SESSION_INFO_1W>(nameof(WTS_SESSION_INFO_1W.pDomainName));
  }

  /// <summary>
  /// WTSINFOW. Every field has a fixed size, so the layout does not depend on pointer size.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ns-wtsapi32-wtsinfow
  /// </summary>
  internal static class WtsInfo {
    internal const int Size = 216;
    internal const int State = 0;
    internal const int SessionId = 4;
    internal const int IncomingBytes = 8;
    internal const int OutgoingBytes = 12;
    internal const int IncomingFrames = 16;
    internal const int OutgoingFrames = 20;
    internal const int IncomingCompressedBytes = 24;
    internal const int OutgoingCompressedBytes = 28;
    internal const int WinStationName = 32;
    internal const int WinStationNameLength = 32;
    internal const int Domain = 96;
    internal const int DomainLength = 17;
    internal const int UserName = 130;
    internal const int UserNameLength = 21;
    internal const int ConnectTime = 176;
    internal const int DisconnectTime = 184;
    internal const int LastInputTime = 192;
    internal const int LogonTime = 200;
    internal const int CurrentTime = 208;
  }

  /// <summary>
  /// WTSCLIENTW. Every field has a fixed size, so the layout does not depend on pointer size.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ns-wtsapi32-wtsclientw
  /// </summary>
  internal static class WtsClient {
    internal const int Size = 2304;
    internal const int ClientName = 0;
    internal const int ClientNameLength = 21;
    internal const int Domain = 42;
    internal const int DomainLength = 18;
    internal const int UserName = 78;
    internal const int UserNameLength = 21;
    internal const int WorkDirectory = 120;
    internal const int InitialProgram = 642;
    internal const int PathLength = 261;
    internal const int EncryptionLevel = 1164;
    internal const int ClientAddressFamily = 1168;
    internal const int ClientAddress = 1172;
    internal const int ClientAddressLength = 31;
    internal const int HRes = 1234;
    internal const int VRes = 1236;
    internal const int ColorDepth = 1238;
    internal const int ClientDirectory = 1240;
    internal const int ClientBuildNumber = 1764;
    internal const int ClientHardwareId = 1768;
    internal const int ClientProductId = 1772;
    internal const int OutBufCountHost = 1774;
    internal const int OutBufCountClient = 1776;
    internal const int OutBufLength = 1778;
    internal const int DeviceId = 1780;
  }

  /// <summary>
  /// WTS_CLIENT_ADDRESS. The address bytes start two bytes into the Address field.
  /// https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ns-wtsapi32-wts_client_address
  /// </summary>
  internal static class ClientAddress {
    internal const int Size = 24;
    internal const int AddressFamily = 0;
    internal const int Address = 4;
    internal const int AddressLength = 20;
    internal const int IpOffset = 2;
  }
}
