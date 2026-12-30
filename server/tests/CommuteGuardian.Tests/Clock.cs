namespace CommuteGuardian.Tests;

/// <summary>A clock that tests can set.</summary>
internal sealed class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;
}
