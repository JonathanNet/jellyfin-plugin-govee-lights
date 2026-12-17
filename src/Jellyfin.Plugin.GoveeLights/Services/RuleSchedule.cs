using System.Globalization;
using Jellyfin.Plugin.GoveeLights.Configuration;

namespace Jellyfin.Plugin.GoveeLights.Services;

/// <summary>
/// Evaluates the optional per-rule time-of-day window using the configured
/// time-window time zone, or the server's local time zone when none is selected.
/// </summary>
internal static class RuleSchedule
{
    /// <summary>
    /// Gets the current time in the time zone used for rule time windows.
    /// </summary>
    /// <param name="config">Plugin configuration containing the optional time-zone id.</param>
    /// <returns>Current time in the configured time zone, or server local time.</returns>
    public static DateTimeOffset GetTimeWindowNow(PluginConfiguration config)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var timeZoneId = config.TimeWindowTimeZone?.Trim();

        if (string.IsNullOrEmpty(timeZoneId))
        {
            return nowUtc.ToLocalTime();
        }

        try
        {
            var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTime(nowUtc, timeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // Keep the server-local behavior for an unrecognized saved value.
            return nowUtc.ToLocalTime();
        }
    }

    /// <summary>
    /// Returns whether a rule's configured time window includes the supplied local time.
    /// </summary>
    /// <param name="mapping">Rule to evaluate.</param>
    /// <param name="localNow">Current server-local time.</param>
    /// <returns><c>true</c> when the rule is outside no window or is inside its window.</returns>
    public static bool IsActive(GoveeMapping mapping, DateTimeOffset localNow)
    {
        if (!mapping.TimeWindowEnabled)
        {
            return true;
        }

        if (!TryParseTime(mapping.ActiveFrom, out var start)
            || !TryParseTime(mapping.ActiveTo, out var end))
        {
            // Fail closed for corrupt/partially saved windows: a rule that claims to
            // be time-limited must not run when its limits cannot be evaluated.
            return false;
        }

        var time = localNow.TimeOfDay;

        if (start == end)
        {
            return true;
        }

        return start < end
            ? time >= start && time < end
            : time >= start || time < end;
    }

    /// <summary>
    /// Parses HH:mm (or HH:mm:ss) into a time of day.
    /// </summary>
    /// <param name="value">Time text.</param>
    /// <param name="result">Parsed time.</param>
    /// <returns><c>true</c> when the value is a valid time of day.</returns>
    public static bool TryParseTime(string? value, out TimeSpan result)
    {
        result = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Trim().Split(':');
        if (parts.Length is not (2 or 3))
        {
            return false;
        }

        if (!int.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || hours is < 0 or > 23
            || minutes is < 0 or > 59)
        {
            return false;
        }

        var seconds = 0;
        if (parts.Length == 3
            && (!int.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds)
                || seconds is < 0 or > 59))
        {
            return false;
        }

        result = new TimeSpan(hours, minutes, seconds);
        return true;
    }
}
