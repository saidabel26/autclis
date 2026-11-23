using System.Diagnostics;

namespace Autclis;

/// <summary>
/// A recording split at its wait points: a lead part played as recorded, then one segment per wait
/// point. Each segment starts when its signal appears.
/// </summary>
internal sealed record DetectionPlan(List<MacroEvent> Lead, List<DetectionSegment> Segments)
{
    internal static DetectionPlan Build(List<MacroEvent> events, IEnumerable<WaitPoint> waitPoints)
    {
        var points = waitPoints.Where(point => point.IsValid).OrderBy(point => point.TimestampMs).ToList();
        var ordered = events.OrderBy(item => item.TimestampMs).ToList();
        var lead = ordered.Where(item => points.Count == 0 || item.TimestampMs < points[0].TimestampMs).ToList();
        var segments = new List<DetectionSegment>();
        for (var index = 0; index < points.Count; index++)
        {
            var start = points[index].TimestampMs;
            var end = index + 1 < points.Count ? points[index + 1].TimestampMs : long.MaxValue;
            var part = ordered.Where(item => item.TimestampMs >= start && item.TimestampMs < end).ToList();
            segments.Add(DetectionSegment.Create(points[index], part));
        }
        return new DetectionPlan(lead, segments);
    }

    /// <summary>
    /// Start of the longest pause between two actions (clicks, keys, wheel), used to place a wait point
    /// on recordings that were not marked while recording. Null when there is no clear pause.
    /// </summary>
    internal static long? FindLongestPause(List<MacroEvent> events)
    {
        var actions = events.Where(item => item.Type != "Move").OrderBy(item => item.TimestampMs).ToList();
        long longest = 0;
        long? gate = null;
        for (var index = 1; index < actions.Count; index++)
        {
            var gap = actions[index].TimestampMs - actions[index - 1].TimestampMs;
            if (gap > longest) { longest = gap; gate = actions[index].TimestampMs; }
        }
        return longest >= 300 ? gate : null;
    }

    /// <summary>Suggested mode for what follows a wait point: a burst of clicks suggests clicking while visible.</summary>
    internal static WaitMode SuggestMode(List<MacroEvent> events, long fromMs)
    {
        var after = events.Where(item => item.TimestampMs >= fromMs).ToList();
        if (after.Any(item => item.Type == "KeyDown")) return WaitMode.Continue;
        var presses = after.Where(item => item.Type == "MouseDown").ToList();
        return presses.Count >= 3 && presses.All(item => item.Data == presses[0].Data) ? WaitMode.ClickWhileVisible : WaitMode.Continue;
    }
}

/// <summary>
/// The part of a recording that follows one wait point. In <see cref="WaitMode.ClickWhileVisible"/>
/// the recorded burst of clicks is described by <see cref="Burst"/>; events before and after it are
/// still played as recorded.
/// </summary>
internal sealed record DetectionSegment(WaitPoint Wait, List<MacroEvent> Events, ClickBurst? Burst, List<MacroEvent> BeforeBurst, List<MacroEvent> AfterBurst)
{
    internal static DetectionSegment Create(WaitPoint wait, List<MacroEvent> events)
    {
        if (wait.Mode != WaitMode.ClickWhileVisible) return new DetectionSegment(wait, events, null, [], []);
        var burst = ClickBurst.Find(events);
        if (burst is null) return new DetectionSegment(wait, events, null, [], []);
        bool IsBurstClick(MacroEvent item) => item.Type is "MouseDown" or "MouseUp" && item.Data == burst.Button;
        var before = events.Where(item => item.TimestampMs < burst.StartMs).ToList();
        var after = events.Where(item => item.TimestampMs > burst.EndMs || (item.TimestampMs == burst.EndMs && !IsBurstClick(item))).ToList();
        return new DetectionSegment(wait, events, burst, before, after);
    }
}

/// <summary>A run of clicks with one mouse button: when it starts and ends, and its rhythm.</summary>
internal sealed record ClickBurst(int Button, long StartMs, long EndMs, double IntervalMs, double HoldMs)
{
    internal static ClickBurst? Find(List<MacroEvent> events)
    {
        var first = events.FirstOrDefault(item => item.Type == "MouseDown");
        if (first is null) return null;
        var button = first.Data;
        var presses = events.Where(item => item.Type == "MouseDown" && item.Data == button).ToList();
        var holds = new List<double>();
        long end = presses[^1].TimestampMs;
        foreach (var press in presses)
        {
            var release = events.FirstOrDefault(item => item.Type == "MouseUp" && item.Data == button && item.TimestampMs >= press.TimestampMs);
            if (release is null) continue;
            holds.Add(release.TimestampMs - press.TimestampMs);
            end = Math.Max(end, release.TimestampMs);
        }
        var interval = presses.Count > 1 ? (presses[^1].TimestampMs - presses[0].TimestampMs) / (double)(presses.Count - 1) : 120;
        interval = Math.Clamp(interval, 30, 1000);
        var hold = Math.Clamp(holds.Count > 0 ? holds.Average() : 40, 10, interval - 10);
        return new ClickBurst(button, presses[0].TimestampMs, end, interval, hold);
    }
}

/// <summary>
/// Plays a <see cref="DetectionPlan"/> in a loop. Input, screen checks and status are injectable so the
/// sequencing can be tested without touching the real mouse or screen.
/// </summary>
internal sealed class DetectionRunner
{
    internal Func<DetectionSignal, bool> IsVisible { get; init; } = ScreenDetector.IsVisible;
    internal Action<MacroEvent> Play { get; init; } = NativeAutomation.Play;
    internal Action ReleaseAll { get; init; } = NativeAutomation.ReleaseAllHeldInputs;
    internal Action<string> Status { get; init; } = _ => { };

    internal double PollMs { get; init; } = 33;
    internal double WaitTimeoutMs { get; init; } = 30000;
    internal double LostMinimumMs { get; init; } = 300;
    internal double BurstSafetyMs { get; init; } = 20000;
    internal double RetryPauseMs { get; init; } = 1000;

    /// <param name="cycleMs">Recorded cycle length (including the final pause).</param>
    internal void Run(DetectionPlan plan, long cycleMs, int? repetitions, CancellationToken token)
    {
        var loopCount = 0;
        while (!token.IsCancellationRequested && (!repetitions.HasValue || loopCount < repetitions.Value))
        {
            var clock = Stopwatch.StartNew();
            double Now() => clock.Elapsed.TotalMilliseconds;
            double shift = 0; // playback time = recorded time + shift
            var completed = true;

            Status("PLAYING");
            PlayEvents(plan.Lead, clock, shift, token);

            foreach (var segment in plan.Segments)
            {
                Status("WAITING FOR SIGNAL");
                if (!WaitForSignal(segment.Wait.Signal, clock, token))
                {
                    Status("SIGNAL NOT FOUND");
                    completed = false;
                    break;
                }
                shift = Now() - segment.Wait.TimestampMs;

                if (segment.Burst is not { } burst)
                {
                    Status("PLAYING");
                    PlayEvents(segment.Events, clock, shift, token);
                    continue;
                }

                Status("SIGNAL DETECTED");
                PlayEvents(segment.BeforeBurst, clock, shift, token);
                ClickWhileVisible(segment.Wait.Signal, burst, clock, token);
                shift = Now() - burst.EndMs;
                Status("PLAYING");
                PlayEvents(segment.AfterBurst, clock, shift, token);
            }

            ReleaseAll();
            loopCount++;
            if (!repetitions.HasValue || loopCount < repetitions.Value)
                NativeAutomation.WaitUntil(clock, completed ? cycleMs + shift : Now() + RetryPauseMs, token);
        }
    }

    private void PlayEvents(List<MacroEvent> events, Stopwatch clock, double shift, CancellationToken token)
    {
        foreach (var item in events)
        {
            NativeAutomation.WaitUntil(clock, item.TimestampMs + shift, token);
            Play(item);
        }
    }

    private bool WaitForSignal(DetectionSignal signal, Stopwatch clock, CancellationToken token)
    {
        var start = clock.Elapsed.TotalMilliseconds;
        while (clock.Elapsed.TotalMilliseconds - start < WaitTimeoutMs)
        {
            token.ThrowIfCancellationRequested();
            if (IsVisible(signal)) return true;
            NativeAutomation.WaitUntil(clock, clock.Elapsed.TotalMilliseconds + PollMs, token);
        }
        return false;
    }

    private void ClickWhileVisible(DetectionSignal signal, ClickBurst burst, Stopwatch clock, CancellationToken token)
    {
        double Now() => clock.Elapsed.TotalMilliseconds;
        var press = new MacroEvent { Type = "MouseDown", Data = burst.Button };
        var release = new MacroEvent { Type = "MouseUp", Data = burst.Button };
        var lostAfter = Math.Max(LostMinimumMs, burst.IntervalMs * 2.5);
        var start = Now();
        var lastSeen = start;
        var next = start;
        while (Now() - start < BurstSafetyMs)
        {
            NativeAutomation.WaitUntil(clock, next, token);
            Play(press);
            NativeAutomation.WaitUntil(clock, next + burst.HoldMs, token);
            Play(release);
            next = Math.Max(next + burst.IntervalMs, Now());
            if (IsVisible(signal)) lastSeen = Now();
            else if (Now() - lastSeen > lostAfter) break;
        }
    }
}
