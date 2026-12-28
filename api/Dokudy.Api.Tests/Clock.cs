namespace Dokudy.Api.Tests;

/// <summary>A clock that only moves when told to.</summary>
public sealed class Clock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Current { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Current;
}
