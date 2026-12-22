using System.Windows;
using DeskBot.Core.Settings;

namespace DeskBot.App.UI;

internal static class MotionPreference
{
    /// <summary>On when the user asked for it here, or turned off "Animation effects" in Windows.</summary>
    public static bool IsReduced(AppSettings s) => s.ReducedMotion || !SystemParameters.ClientAreaAnimation;
}
