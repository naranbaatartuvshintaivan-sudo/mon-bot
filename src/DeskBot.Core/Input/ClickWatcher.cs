namespace DeskBot.Core.Input;

/// <summary>Finds mouse presses by polling, so no global mouse hook is needed.</summary>
public sealed class ClickWatcher
{
    private bool? _wasDown;

    /// <param name="down">The button is down now.</param>
    /// <param name="pressedSinceLast">The button went down since the previous poll, even if it is up again.</param>
    /// <returns>True once per press.</returns>
    public bool Update(bool down, bool pressedSinceLast)
    {
        var clicked = _wasDown == false && (down || pressedSinceLast);
        _wasDown = down;
        return clicked;
    }
}
