using LifeHub.Core.LifeOs;
namespace LifeHub.Tests.Core.LifeOs;

public class DebugLabsTests
{
    [Theory]
    [InlineData("ring-wrap")]
    [InlineData("scheduler")]
    [InlineData("isr-log")]
    [InlineData("timer")]
    public void Each_fault_is_observable_and_the_repair_passes_the_checks(string key)
    {
        foreach (var n in new[] { 4, 8, 12 })
        {
            Assert.False(DebugLabs.Run(key, false, n).Passed);
            Assert.True(DebugLabs.Run(key, true, n).Passed);
        }
        var lab = DebugLabs.Find(key);
        Assert.InRange(DebugLabs.Prediction(key), 0, lab.Predictions.Count - 1);
        Assert.InRange(lab.Repair, 0, lab.Repairs.Count - 1);
    }
    [Fact]
    public void Buffer_repair_accounts_for_dropped_bytes_instead_of_silently_overwriting()
    {
        var result = DebugLabs.Run("ring-wrap", true, 8);
        Assert.Contains("1, 2, 3, 4", result.Summary, StringComparison.Ordinal);
        Assert.Contains("Explicitly rejected: 4", result.Summary, StringComparison.Ordinal);
    }
    [Fact]
    public void Unknown_labs_and_unbounded_trace_lengths_are_refused()
    {
        Assert.Throws<ArgumentException>(() => DebugLabs.Run("unknown", true));
        Assert.Throws<ArgumentOutOfRangeException>(() => DebugLabs.Run("timer", true, 100000));
    }
}
