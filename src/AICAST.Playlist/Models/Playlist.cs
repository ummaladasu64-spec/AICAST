using System.Globalization;

namespace AICAST.Playlist.Models;

public sealed record Playlist(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    bool IsLooping,
    int? RepeatCount,
    IReadOnlyList<PlaylistItem> Items)
{
    public TimeSpan? TotalDuration
    {
        get
        {
            if (Items.Any(item => item.EffectiveDuration is null))
            {
                return null;
            }

            var ticks = Items.Select((item, index) =>
                    item.EffectiveDuration!.Value.Ticks -
                    (index > 0 && item.Transition == PlaylistTransition.Fade
                        ? item.TransitionDuration.Ticks
                        : 0))
                .Sum();
            return TimeSpan.FromTicks(ticks);
        }
    }

    public string DurationDisplay => TotalDuration is { } duration
        ? $"{(long)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
        : "Unknown";
}
