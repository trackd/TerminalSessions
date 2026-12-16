using System.Management.Automation;

namespace TerminalSessions.Cmdlets;

internal static class SessionConfirmation
{
  internal static string DescribeTarget(SessionInfo session)
  {
    string target = $"Session {session.SessionId} on {session.ComputerName}";
    return string.IsNullOrEmpty(session.UserName)
      ? target
      : $"{target} for {session.UserName}";
  }

  internal static bool CanSkipDefaultPrompt(PSCmdlet cmdlet)
  {
    var parameters = cmdlet.MyInvocation.BoundParameters;
    // An explicit -Confirm asks for the prompt that -Force would otherwise skip.
    if (parameters.TryGetValue("Confirm", out var confirm) && LanguagePrimitives.IsTrue(confirm))
      return false;

    // An explicit switch value takes precedence over the caller's preference.
    object preview = parameters.TryGetValue("WhatIf", out var whatIf)
      ? whatIf
      : cmdlet.GetVariableValue("WhatIfPreference");
    return !LanguagePrimitives.IsTrue(preview);
  }
}
