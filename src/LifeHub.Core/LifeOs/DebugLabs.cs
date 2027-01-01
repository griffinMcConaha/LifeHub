namespace LifeHub.Core.LifeOs;

public sealed record DebugLab(string Key, string Title, string Topic, string Brief, string Code,
    IReadOnlyList<string> Predictions, IReadOnlyList<string> Repairs, int Repair, string Explanation, string LessonKey);
public sealed record DebugCheck(string Name, bool Passed);
public sealed record DebugRun(string Summary, IReadOnlyList<string> Trace, IReadOnlyList<DebugCheck> Checks)
{
    public bool Passed => Checks.Count > 0 && Checks.All(c => c.Passed);
}

/// <summary>Bounded, deterministic teaching models. They never compile or execute submitted code.</summary>
public static class DebugLabs
{
    public const string Area = "Embedded labs";
    public static IReadOnlyList<DebugLab> All { get; } =
    [
        new("ring-wrap", "The buffer that looks empty", "UART ring buffer",
            "A producer writes 4, 8 or 12 bytes to a four-slot ring before the consumer runs. The only state is head and tail. Predict what the consumer sees.",
            "buffer[head] = byte;\nhead = (head + 1) % 4;\n// Consumer: while (tail != head) read(buffer[tail++ % 4]);",
            ["The consumer sees no bytes", "It reads every byte in order", "The producer stops automatically"],
            ["Make head volatile", "Track occupancy and reject a write when full", "Rename head and tail"], 1,
            "After a whole number of wraps, head equals tail, so full and empty are indistinguishable. Volatile doesn't add capacity or a full-state check. This model's repair tracks occupancy, keeps FIFO order and explicitly rejects new bytes once full. On hardware, synchronization between producer and consumer still needs its own design.", "c-bit-manipulation"),
        new("scheduler", "Why the logger never runs", "FreeRTOS scheduling",
            "On one core, Sensor has higher priority than Logger. Both are ready. Sensor loops forever without waiting. Run a short trace, then repair it.",
            "void sensor(void *arg) {\n  for (;;) { sample_sensor(); }\n}\n// Logger is lower priority and also ready.",
            ["Logger runs on alternate ticks", "Both tasks receive equal CPU time", "Sensor runs every slot; Logger is starved"],
            ["Raise Sensor's priority", "Rename Logger", "Make Sensor block between samples"], 2,
            "A ready higher-priority task wins on this single-core model. Blocking Sensor lets Logger run; increasing the priority makes no room for it. The repaired teaching trace alternates work and blocked slots. Real timing depends on the tick rate, interrupts and work duration.", "frt-tasks"),
        new("isr-log", "The ISR that loses serial bytes", "Interrupt latency",
            "A byte arrives each time unit. The receive ISR spends three time units printing a log. This simplified receiver has no pending-byte hardware buffer: bytes arriving while the ISR is busy are lost.",
            "void RX_IRQHandler(void) {\n  byte = RX_DATA;\n  blocking_log(byte); // takes 3 arrival periods\n}",
            ["Some incoming bytes are lost", "Every byte is received", "No interrupt runs"],
            ["Print a longer diagnostic", "Queue the byte and log outside the ISR", "Change the variable name"], 1,
            "The slow handler occupies the receiver across later arrivals. The repair uses a bounded queue large enough for this finite burst and defers logging. Real UART FIFOs, priorities and overrun flags must be checked on the target; this trace is an explicit simplified model.", "frt-isr"),
        new("timer", "A timer that runs slightly slow", "Timer counts",
            "Assume a 1 MHz timer input and an up-counter whose prescaler and auto-reload both count from zero. The intended output is 100 Hz. Check the two programmed values.",
            "PSC = 1000;\nARR = 10;\n// rate = 1,000,000 / ((PSC + 1) * (ARR + 1))",
            ["Exactly 100 Hz", "Slightly slower than 100 Hz", "The counter cannot start"],
            ["Program PSC=999 and ARR=9", "Program PSC=1001 and ARR=11", "Rename the timer handle"], 0,
            "The register values represent one less than each divider count. The original period is 1001 × 11 input ticks, while the repaired period is 1000 × 10 = 10,000 ticks. The model assumes the stated input clock and counting mode; it doesn't infer a board's clock tree.", "frt-timing"),
    ];
    public static DebugLab Find(string key) => All.SingleOrDefault(l => l.Key == key) ?? throw new ArgumentException("Unknown lab.", nameof(key));
    public static int Prediction(string key) => key switch { "ring-wrap" or "isr-log" => 0, "scheduler" => 2, "timer" => 1, _ => throw new ArgumentException("Unknown lab.", nameof(key)) };

    public static DebugRun Run(string key, bool repaired, int samples = 8)
    {
        _ = Find(key);
        if (samples is not (4 or 8 or 12)) throw new ArgumentOutOfRangeException(nameof(samples));
        var trace = new List<string>();
        if (key == "ring-wrap")
        {
            var buffer = new int[4]; var head = 0; var tail = 0; var count = 0; var rejected = 0;
            for (var n = 1; n <= samples; n++)
            {
                if (repaired && count == buffer.Length) { rejected++; trace.Add($"Byte {n}: full, rejected explicitly"); continue; }
                buffer[head] = n; head = (head + 1) % buffer.Length; count++;
                trace.Add($"Write {n}: head={head}, tail={tail}");
            }
            var read = new List<int>();
            while (repaired ? count > 0 : tail != head) { read.Add(buffer[tail]); tail = (tail + 1) % 4; count--; }
            return new($"Read {read.Count} bytes: {(read.Count == 0 ? "none" : string.Join(", ", read))}. Explicitly rejected: {rejected}.", trace,
                [new("FIFO data retained", read.SequenceEqual(Enumerable.Range(1, Math.Min(4, samples)))), new("Every input accounted for", read.Count + rejected == samples)]);
        }
        if (key == "scheduler")
        {
            var logger = 0;
            for (var tick = 0; tick < samples; tick++) { var sensor = !repaired || tick % 2 == 0; if (!sensor) logger++; trace.Add($"Slot {tick}: {(sensor ? "Sensor" : "Logger (Sensor blocked)")}"); }
            return new($"Logger ran in {logger} of {samples} slots.", trace, [new("Logger gets execution time", logger > 0), new("Sensor still runs", logger < samples)]);
        }
        if (key == "isr-log")
        {
            var busyUntil = -1; var received = 0;
            for (var time = 0; time < samples; time++) { var accepted = repaired || time >= busyUntil; if (accepted) { received++; busyUntil = time + 3; } trace.Add($"Arrival {time}: {(accepted ? repaired ? "queued; ISR returns" : "received; ISR starts logging" : "lost while ISR busy")}"); }
            return new($"Received {received} of {samples} bytes; lost {samples - received}.", trace, [new("All burst bytes retained", received == samples), new("ISR work is bounded and deferred", repaired)]);
        }
        var prescaler = repaired ? 999 : 1000; var reload = repaired ? 9 : 10;
        var period = (prescaler + 1) * (reload + 1); var hz = 1_000_000m / period;
        trace.Add($"Divider counts: {prescaler + 1} × {reload + 1}"); trace.Add($"Period: {period} input ticks");
        return new($"Output: {hz.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} Hz.", trace, [new("Period is 10,000 ticks", period == 10_000), new("Output is 100 Hz", hz == 100m)]);
    }
}
