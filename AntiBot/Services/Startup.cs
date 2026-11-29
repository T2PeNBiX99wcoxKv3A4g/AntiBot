using System.Diagnostics;

namespace AntiBot.Services;

/// <summary>
///     The clock the startup log line is measured against.
/// </summary>
/// <remarks>
///     <see cref="Mark" /> is the first thing <c>Main</c> does, so the number covers everything the
///     process does before the interface reports that it rendered.
/// </remarks>
internal static class Startup
{
    private static long _started;

    /// <summary>Starts the clock. The first call wins, so a later one never resets it.</summary>
    public static void Mark() => Interlocked.CompareExchange(ref _started, Stopwatch.GetTimestamp(), 0);

    /// <summary>Milliseconds since <see cref="Mark" />, or zero when it was never called.</summary>
    public static long ElapsedMilliseconds =>
        _started == 0 ? 0 : (long)Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
}
