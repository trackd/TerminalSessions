using System.ComponentModel;
using System.Globalization;

namespace TerminalSessions;

/// <summary>
/// Column text for the TerminalSessions format views. The views call these methods so a table
/// row costs one static call per column instead of building colour tables in script.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SessionFormat {
  private const string Reset = "\u001b[0m";
  private const string Dim = "\u001b[90m";
  private const string Online = "\u001b[92m";
  private const string Days = "\u001b[31;1m";
  private const string Hours = "\u001b[33;1m";
  private const string Minutes = "\u001b[96m";
  private const string Seconds = "\u001b[32m";

  // Built once so a state column allocates nothing per row.
  private static readonly string[] StateText = BuildStateText();

  /// <summary>Returns the state, coloured for disconnected and online sessions.</summary>
  public static string State(WtsConnectState state) {
    int index = (int)state;
    return index >= 0 && index < StateText.Length ? StateText[index] : state.ToString();
  }

  /// <summary>Returns DOMAIN\user, or the user alone when there is no domain.</summary>
  public static string User(string? domain, string? user) {
    if (string.IsNullOrEmpty(domain))
      return user ?? string.Empty;
    return string.IsNullOrEmpty(user) ? domain! : domain + "\\" + user;
  }

  /// <summary>Returns a compact idle time coloured by how long the session has been idle.</summary>
  public static string Idle(TimeSpan? idle) {
    if (idle is not TimeSpan time)
      return string.Empty;

    CultureInfo culture = CultureInfo.CurrentCulture;
    if (time.TotalDays >= 1)
      return string.Format(culture, "{0}{1}d{2}h{3}", Days, time.Days, time.Hours, Reset);
    if (time.TotalHours >= 1)
      return string.Format(culture, "{0}{1}h{2}m{3}", Hours, time.Hours, time.Minutes, Reset);
    if (time.TotalMinutes >= 1)
      return string.Format(culture, "{0}{1}m{2}s{3}", Minutes, time.Minutes, time.Seconds, Reset);
    return string.Format(culture, "{0}{1:0.0}s{2}", Seconds, time.TotalSeconds, Reset);
  }

  /// <summary>Returns the client resolution as width x height, or nothing when it is unknown.</summary>
  public static string Resolution(ushort width, ushort height)
    => width == 0 && height == 0 ? string.Empty : width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture);

  private static string[] BuildStateText() {
    var values = (WtsConnectState[])Enum.GetValues(typeof(WtsConnectState));
    int length = 0;
    foreach (var value in values)
      length = Math.Max(length, (int)value + 1);

    var text = new string[length];
    foreach (var value in values) {
      string name = value.ToString();
      text[(int)value] = value switch {
        WtsConnectState.Disconnected => Dim + name + Reset,
        WtsConnectState.Active or WtsConnectState.Connected => Online + name + Reset,
        _ => name
      };
    }
    return text;
  }
}
