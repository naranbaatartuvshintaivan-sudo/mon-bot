using DeskBot.Core.Settings;
using DeskBot.Core.Storage;
using DeskBot.Core.Updates;

namespace DeskBot.Core.Tests;

public class UpdateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void First_check_is_due_at_once() => Assert.True(UpdateSchedule.IsDue(true, null, T0));

    [Theory]
    [InlineData(1, false)]
    [InlineData(23.9, false)]
    [InlineData(24, true)]
    [InlineData(-48, true)] // the clock was set back: do not wait for the old date
    public void One_check_per_day(double hoursLater, bool due) =>
        Assert.Equal(due, UpdateSchedule.IsDue(true, T0, T0.AddHours(hoursLater)));

    [Fact]
    public void Switched_off_means_never() => Assert.False(UpdateSchedule.IsDue(false, null, T0));

    [Fact]
    public void Settings_keep_the_switch_and_the_last_check()
    {
        var path = Path.Combine(Path.GetTempPath(), $"deskbot-{Guid.NewGuid():N}.json");
        try
        {
            Assert.True(new AppSettings().AutoUpdate);
            JsonFileStore.SaveAtomic(path, new AppSettings { AutoUpdate = false, LastUpdateCheck = T0 });
            var read = JsonFileStore.LoadOrDefault(path, () => new AppSettings());
            Assert.False(read.AutoUpdate);
            Assert.Equal(T0, read.LastUpdateCheck);
        }
        finally { File.Delete(path); }
    }
}
