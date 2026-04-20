using System.Globalization;

namespace Tasklist.App.Models;

public static class TaskDeadline
{
    public static string? ToIsoDateString(DateTimeOffset? dueAt)
    {
        return dueAt?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static DateTimeOffset FromLocalDate(DateTime localDate)
    {
        var deadline = localDate.Date.AddDays(1).AddTicks(-1);
        return new DateTimeOffset(deadline, TimeZoneInfo.Local.GetUtcOffset(deadline));
    }

    public static bool TryParse(string? value, out DateTimeOffset? dueAt)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            dueAt = null;
            return true;
        }

        if (DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var localDate))
        {
            dueAt = FromLocalDate(localDate);
            return true;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            dueAt = parsed;
            return true;
        }

        dueAt = null;
        return false;
    }
}
