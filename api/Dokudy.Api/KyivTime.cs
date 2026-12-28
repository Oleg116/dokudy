namespace Dokudy.Api;

public static class KyivTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public static DateOnly Today(TimeProvider time) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone).DateTime);

    /// <summary>The given moment, or now if it has already passed.</summary>
    public static DateTimeOffset NotBefore(DateOnly date, TimeOnly at, TimeProvider time)
    {
        var moment = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(at), Zone));
        var now = time.GetUtcNow();
        return moment > now ? moment : now;
    }
}
