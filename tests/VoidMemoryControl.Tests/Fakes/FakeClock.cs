using VoidMemoryControl.Core.Time;

namespace VoidMemoryControl.Tests.Fakes;

public sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}
