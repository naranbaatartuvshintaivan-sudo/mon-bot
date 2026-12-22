namespace DeskBot.Core.Computer;

/// <summary>
/// Local rules that do not depend on the model. Text on a web page can try to give the model orders,
/// so the steps that could do the most harm always wait for a click by the user.
/// </summary>
public static class ActionPolicy
{
    public const int MaxTurns = 40;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(5);
    /// <summary>Physical pixels. A cursor this far from where the robot left it means the user took the mouse.</summary>
    public const int TakeoverDistance = 40;

    private static readonly HashSet<string> CommandWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd", "powershell", "pwsh", "powershell_ise", "WindowsTerminal", "conhost", "OpenConsole", "wsl", "bash", "mintty", "regedit",
    };

    /// <param name="process">Process name of the foreground window, without ".exe".</param>
    /// <param name="isDialog">The window class is "#32770"; with Explorer that is the Run box.</param>
    public static bool RunsCommands(string process, bool isDialog) =>
        CommandWindows.Contains(process) || (isDialog && process.Equals("explorer", StringComparison.OrdinalIgnoreCase));

    /// <summary>Why this step needs the user's permission, or null when it does not.</summary>
    public static string? NeedsApproval(ComputerAction action, bool runsCommands) => action switch
    {
        ComputerAction.TypeText t when runsCommands => $"Команд бичих: {Shorten(t.Text)}",
        ComputerAction.Keys k when runsCommands && k.Codes.Contains(KeyNames.Enter) => "Бичсэн командыг ажиллуулах",
        ComputerAction.Keys k when k.Codes.Contains(KeyNames.Shift) && k.Codes.Contains(KeyNames.Delete) => "Бүрмөсөн устгах (Shift+Delete)",
        _ => null,
    };

    private static string Shorten(string s)
    {
        s = s.ReplaceLineEndings(" ");
        return s.Length <= 90 ? s : s[..90] + "…";
    }
}
