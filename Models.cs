namespace Autclis;

public sealed class MacroFile
{
    public string Name { get; set; } = "Untitled behavior";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    /// <summary>
    /// Total length of the behavior, including the pause after the last event (up to the moment the
    /// stop hotkey or button was used). 0 in files created before this field existed.
    /// </summary>
    public long DurationMs { get; set; }

    public List<MacroEvent> Events { get; set; } = [];

    /// <summary>
    /// Points where detection playback waits for something to appear on screen. Empty when none.
    /// </summary>
    public List<WaitPoint> WaitPoints { get; set; } = [];

    /// <summary>
    /// Legacy single signal (first detection version). Read for compatibility and converted into a
    /// wait point at the longest pause; never written by current versions.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DetectionSignal? Signal { get; set; }

    /// <summary>Effective cycle length: never shorter than the last event.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public long EffectiveDurationMs => Math.Max(DurationMs, Events.Count == 0 ? 0 : Events.Max(item => item.TimestampMs));
}

/// <summary>What detection playback does once a wait point's signal appears.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<WaitMode>))]
public enum WaitMode
{
    /// <summary>Play the rest of the recording as recorded, starting when the signal appeared.</summary>
    Continue,

    /// <summary>Replace the recorded burst of clicks with clicks at the same rhythm while the signal is visible.</summary>
    ClickWhileVisible
}

public sealed class WaitPoint
{
    /// <summary>Recording time at which playback waits for the signal.</summary>
    public long TimestampMs { get; set; }
    public WaitMode Mode { get; set; }
    public DetectionSignal Signal { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Signal.Width > 0 && Signal.Height > 0 && Signal.Pixels.Length == Signal.Width * Signal.Height;
}

public static class MacroCleanup
{
    /// <summary>
    /// Removes every press of a hotkey (its key plus the modifier pressed just before it and released
    /// just after it) from anywhere in a recording, e.g. the "capture signal" hotkey used mid-recording.
    /// Returns how many presses were removed.
    /// </summary>
    public static int RemoveHotkeyPresses(List<MacroEvent> events, int keyVk, IReadOnlySet<int> modifierVks)
    {
        var removed = 0;
        for (var index = 0; index < events.Count; index++)
        {
            if (events[index].Type != "KeyDown" || events[index].Data != keyVk) continue;
            var toRemove = new HashSet<int> { index };
            // Key releases (and auto-repeats) of the hotkey key until it is released.
            for (var next = index + 1; next < events.Count; next++)
            {
                if (events[next].Data != keyVk || events[next].Type is not ("KeyDown" or "KeyUp")) continue;
                toRemove.Add(next);
                if (events[next].Type == "KeyUp") break;
            }
            // Closest modifier press before the key, and its release after the key release.
            for (var previous = index - 1; previous >= 0; previous--)
            {
                if (events[index].TimestampMs - events[previous].TimestampMs > 2000) break;
                if (events[previous].Type == "KeyDown" && modifierVks.Contains(events[previous].Data))
                {
                    // The modifier press, its auto-repeats, and its first release.
                    var modifier = events[previous].Data;
                    toRemove.Add(previous);
                    for (var next = previous + 1; next < events.Count; next++)
                    {
                        if (events[next].Data != modifier || events[next].Type is not ("KeyDown" or "KeyUp")) continue;
                        toRemove.Add(next);
                        if (events[next].Type == "KeyUp") break;
                    }
                    break;
                }
                if (events[previous].Type is "KeyDown" or "MouseDown") break; // another action: no modifier for this press
            }
            foreach (var position in toRemove.OrderByDescending(position => position)) events.RemoveAt(position);
            removed++;
            index = Math.Max(-1, toRemove.Min() - 1);
        }
        return removed;
    }

    /// <summary>
    /// Removes the stop sequence from the end of a recording: presses of hotkey keys (and modifiers),
    /// unfinished presses, and cursor moves interleaved with them (the user may nudge the mouse while
    /// pressing the stop hotkey). Moves before that sequence are kept. Returns the timestamp of the
    /// first removed key/button event (when the user started stopping), or -1 if nothing was removed.
    /// </summary>
    public static long TrimStopSequence(List<MacroEvent> events, IReadOnlySet<int> stopKeys)
    {
        var firstRemovable = events.Count;
        for (var index = events.Count - 1; index >= 0; index--)
        {
            var item = events[index];
            if (item.Type == "Move") continue;
            var removable = ((item.Type == "KeyDown" || item.Type == "KeyUp") && stopKeys.Contains(item.Data))
                || item.Type == "KeyDown" || item.Type == "MouseDown";
            if (!removable) break;
            firstRemovable = index;
        }
        if (firstRemovable >= events.Count) return -1;
        var cut = events[firstRemovable].TimestampMs;
        events.RemoveRange(firstRemovable, events.Count - firstRemovable);
        return cut;
    }
}

public sealed class MacroEvent
{
    public string Type { get; set; } = "";
    public long TimestampMs { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Data { get; set; }

    public override string ToString() => $"{TimestampMs,6} ms  ·  {Describe()}";

    private string Describe() => Type switch
    {
        "Move" => $"Move cursor to ({X}, {Y})",
        "MouseDown" => $"Press mouse button {Data}",
        "MouseUp" => $"Release mouse button {Data}",
        "Wheel" => $"Mouse wheel ({Data})",
        "KeyDown" => $"Press key {System.Windows.Input.KeyInterop.KeyFromVirtualKey(Data)}",
        "KeyUp" => $"Release key {System.Windows.Input.KeyInterop.KeyFromVirtualKey(Data)}",
        _ => Type
    };
}

/// <summary>
/// A small grayscale snapshot of something that appears on screen (for example a "Click Fast!" prompt)
/// and where it is, relative to the client area of the window that was in front when it was captured.
/// </summary>
public sealed class DetectionSignal
{
    public int Width { get; set; }
    public int Height { get; set; }

    /// <summary>Grayscale pixels, row by row (Width * Height bytes). Serialized as base64.</summary>
    public byte[] Pixels { get; set; } = [];

    /// <summary>Top-left corner relative to the target window's client area.</summary>
    public int ClientX { get; set; }
    public int ClientY { get; set; }

    /// <summary>Absolute screen position, used when no target window is in front.</summary>
    public int ScreenX { get; set; }
    public int ScreenY { get; set; }

    /// <summary>Client size of the target window at capture time (for reference).</summary>
    public int ClientWidth { get; set; }
    public int ClientHeight { get; set; }
}

public sealed class UserSettings
{
    public string AutoHotkey { get; set; } = "Ctrl+F6";
    public string RecordHotkey { get; set; } = "Ctrl+F7";
    public string StopRecordHotkey { get; set; } = "Ctrl+F8";
    public string PlayHotkey { get; set; } = "Ctrl+F9";
    public string SignalHotkey { get; set; } = "Ctrl+F10";
    public bool DetectionEnabled { get; set; }

    /// <summary>How long detection playback waits for a signal: a value and its unit (0 s, 1 min, 2 h).</summary>
    public string SignalWaitValue { get; set; } = "30";
    public int SignalWaitUnit { get; set; }
    public string Interval { get; set; } = "100";
    public int IntervalUnit { get; set; }
    public int AutoClickButton { get; set; }
    public string Repetitions { get; set; } = "10";
    public bool Infinite { get; set; }
    public bool AlwaysOnTop { get; set; }
    public int ThemeIndex { get; set; }
    public int LanguageIndex { get; set; }
    public bool CompactMode { get; set; }
    public string RecordingFolder { get; set; } = "";
    public string PlayRepetitions { get; set; } = "1";
    public bool PlayLoop { get; set; }
    public int CountdownSeconds { get; set; } = 3;
}
