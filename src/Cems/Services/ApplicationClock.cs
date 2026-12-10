namespace Cems.Services;

/// <summary>
/// Single application time policy (Lesson 9): every eligibility decision converts the injected
/// UTC clock to the configured application time zone. Event times are stored as wall-clock
/// datetime2 values in that same zone. Puerto Rico (UTC-04:00) has no daylight-saving time.
/// </summary>
public class ApplicationClock
{
    private readonly TimeProvider _timeProvider;

    public ApplicationClock(TimeProvider timeProvider, IConfiguration configuration)
    {
        _timeProvider = timeProvider;
        Zone = ResolveZone(configuration["Application:TimeZone"]);
    }

    public TimeZoneInfo Zone { get; }

    /// <summary>Current wall-clock time in the application zone (DateTimeKind.Unspecified).</summary>
    public DateTime Now => DateTime.SpecifyKind(
        TimeZoneInfo.ConvertTime(_timeProvider.GetUtcNow(), Zone).DateTime, DateTimeKind.Unspecified);

    /// <summary>Current instant in UTC, for audit-style timestamps.</summary>
    public DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    private static TimeZoneInfo ResolveZone(string? configuredId)
    {
        var candidates = new[] { configuredId, "America/Puerto_Rico", "SA Western Standard Time" };

        foreach (var id in candidates)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("CEMS-UTC-04", TimeSpan.FromHours(-4), "UTC-04:00", "UTC-04:00");
    }
}
