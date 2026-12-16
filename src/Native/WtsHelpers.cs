using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace TerminalSessions.Native;

/// <summary>
/// Reads WTS buffers in place and converts native values.
/// </summary>
internal static class WtsHelpers {
  /// <summary>Reads a NUL-terminated UTF-16 string, or an empty string for a null pointer.</summary>
  internal static string ReadString(IntPtr pointer)
    => pointer == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUni(pointer) ?? string.Empty;

  /// <summary>
  /// Reads a fixed-size UTF-16 field. The field may fill its capacity without a terminator,
  /// so the read never goes past <paramref name="capacity"/> characters.
  /// </summary>
  internal static string ReadFixedString(IntPtr buffer, int offset, int capacity) {
    int length = 0;
    while (length < capacity && Marshal.ReadInt16(buffer, offset + (length * sizeof(char))) != 0)
      length++;
    return length == 0 ? string.Empty : Marshal.PtrToStringUni(IntPtr.Add(buffer, offset), length);
  }

  /// <summary>
  /// Decodes the Address field of WTS_CLIENT_ADDRESS. The IP address starts at byte 2 of the field.
  /// </summary>
  internal static IPAddress? DecodeClientAddress(byte[] address, AddressFamily addressFamily) {
    int length = addressFamily switch {
      AddressFamily.InterNetwork => 4,
      AddressFamily.InterNetworkV6 => 16,
      _ => 0
    };
    if (length == 0 || address.Length < WtsStructures.ClientAddress.IpOffset + length)
      return null;

    byte[] bytes = new byte[length];
    Buffer.BlockCopy(address, WtsStructures.ClientAddress.IpOffset, bytes, 0, length);
    return new IPAddress(bytes);
  }
  /// <summary>
  /// Parses the text form of an address. WTSCLIENTW stores the client address as UTF-16 text.
  /// </summary>
  internal static IPAddress? ParseAddressText(string text)
    => IPAddress.TryParse(text, out var address) ? address : null;

  /// <summary>
  /// Converts a FILETIME in UTC to local time using today's UTC offset, as quser does.
  /// </summary>
  internal static DateTime? ConvertFileTimeToLocal(long fileTime)
    => ConvertFileTimeToLocal(fileTime, TimeZoneInfo.Local, DateTime.UtcNow);

  /// <summary>
  /// Converts a FILETIME in UTC to local time using the offset that <paramref name="zone"/> has at
  /// <paramref name="utcNow"/>, not the offset at the FILETIME's own date.
  /// </summary>
  /// <remarks>
  /// This deliberately matches quser, so a logon from before a daylight saving change shows the
  /// same time in both tools. See https://github.com/trackd/TerminalSessions/issues/1.
  /// </remarks>
  internal static DateTime? ConvertFileTimeToLocal(long fileTime, TimeZoneInfo zone, DateTime utcNow) {
    // Zero means the time is not set. Values past DateTime.MaxValue are not valid times.
    if (fileTime <= 0 || fileTime > MaxFileTime)
      return null;

    long ticks = DateTime.FromFileTimeUtc(fileTime).Ticks + zone.GetUtcOffset(utcNow).Ticks;
    if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
      return null;
    // The value is local wall-clock time, so mark it Local rather than Utc.
    return new DateTime(ticks, DateTimeKind.Local);
  }

  private static readonly long MaxFileTime = DateTime.MaxValue.ToFileTimeUtc();

  /// <summary>Returns the time since the last input, computed from the two UTC FILETIME values.</summary>
  internal static TimeSpan? GetIdleTime(long lastInputTime, long currentTime) {
    if (lastInputTime <= 0 || currentTime <= 0)
      return null;
    long ticks = currentTime - lastInputTime;
    return ticks <= 0 ? TimeSpan.Zero : TimeSpan.FromTicks(ticks);
  }

  /// <summary>
  /// Determines if a session can have a remote client. Console and disconnected sessions have none.
  /// </summary>
  internal static bool ShouldQueryClientName(WtsConnectState state, string? sessionName)
    => state != WtsConnectState.Disconnected && !IsConsole(sessionName);

  /// <summary>Returns true for the physical console session.</summary>
  internal static bool IsConsole(string? sessionName)
    => string.Equals(sessionName, "Console", StringComparison.OrdinalIgnoreCase);
}
