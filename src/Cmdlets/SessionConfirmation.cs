using System.Management.Automation;

namespace TerminalSessions.Cmdlets;

internal static class SessionConfirmation
{
  internal static bool CanSkipDefaultPrompt(PSCmdlet cmdlet)
  {
    var parameters = cmdlet.MyInvocation.BoundParameters;
    if (parameters.ContainsKey("Confirm"))
      return false;

    // An explicit switch value takes precedence over the caller's preference.
    object preview = parameters.TryGetValue("WhatIf", out var whatIf)
      ? whatIf
      : cmdlet.GetVariableValue("WhatIfPreference");
    return !LanguagePrimitives.IsTrue(preview);
  }
}
