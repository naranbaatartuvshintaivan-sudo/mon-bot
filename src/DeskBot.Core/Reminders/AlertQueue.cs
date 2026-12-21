namespace DeskBot.Core.Reminders;

/// <summary>
/// Fired reminders waiting for the Island, one at a time. Port of showNextAlert / dropResolvedAlerts (App.swift).
/// The book is the truth: a reminder that was completed, snoozed or removed anywhere leaves the queue.
/// </summary>
public sealed class AlertQueue(ReminderBook book)
{
    private readonly List<Guid> _waiting = [];
    private Guid? _current;

    /// <summary>The reminder to show now, or null.</summary>
    public Reminder? Current => _current is { } id ? Pending(id) : null;

    public void Enqueue(Guid id)
    {
        if (_current != id && !_waiting.Contains(id)) _waiting.Add(id);
        Refresh();
    }

    /// <summary>Call after every change to the book. Returns true when <see cref="Current"/> is another reminder than before.</summary>
    public bool Refresh()
    {
        var before = _current;
        _waiting.RemoveAll(id => Pending(id) is null);
        if (Current is null)
        {
            _current = _waiting.Count > 0 ? _waiting[0] : null;
            if (_current is not null) _waiting.RemoveAt(0);
        }
        return before != _current;
    }

    private Reminder? Pending(Guid id) => book.Items.Find(r => r.Id == id && r is { Fired: true, Done: false });
}
