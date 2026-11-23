using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Autclis;

public partial class MainWindow : Window
{
    private const int AutoClickHotkeyId = 1;
    private const int RecordHotkeyId = 2;
    private const int StopRecordHotkeyId = 3;
    private const int PlayHotkeyId = 4;
    private const int SignalHotkeyId = 5;

    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    private readonly MacroRecorder _recorder = new();
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    private HwndSource? _windowSource;
    private CancellationTokenSource? _automationCancellation;
    private bool _isAutoClicking;
    private bool _isRecordingStarting;
    private TextBox? _hotkeyCaptureTarget;
    private List<MacroEvent> _events = [];
    private string _macroName = "Untitled behavior";
    private long _macroDurationMs;
    private string? _macroFilePath;
    private List<WaitPoint> _macroWaitPoints = [];

    /// <summary>Screens captured with the signal hotkey while recording, cropped once recording stops.</summary>
    private sealed record PendingCapture(long TimestampMs, ScreenDetector.Frame Frame, ScreenDetector.ClientArea Client);
    private readonly List<PendingCapture> _pendingCaptures = [];
    private bool _isLoadingSettings;
    private bool _compactMode;
    private bool _isUpdatingCompactSwitch;
    private string? _recordingFolder;
    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autclis", "settings.json");

    private bool _isAdjustingColumns;
    private System.Windows.Threading.DispatcherTimer? _notificationTimer;
    private Action? _pendingConfirmAction;

    private sealed record ThemePalette(
        string Surface, string Card, string Accent, string AccentSoft, string OnAccent,
        string Clay, string Ink, string Muted, string Field, string Hairline,
        string TitleSurface, string CloseSurface, string SecondarySurface, string WindowHover);

    private static readonly ThemePalette[] ThemePalettes =
    [
        new("#151923","#E61F2633","#7DE2D1","#263C6B63","#10201E","#F7A95D","#F3F6FB","#A9B5C5","#FF101620","#46546A","#ED171D28","#00000000","#2A35465B","#1AFFFFFF"),
        new("#000000","#FF000000","#FFFFE600","#FF3D3D3D","#FF000000","#FF00FFFF","#FFFFFFFF","#FFFFFFFF","#FF000000","#FFFFFFFF","#FF000000","#00000000","#FF242424","#33FFFFFF"),
        new("#171126","#E6211935","#C5A3FF","#394D347B","#211534","#FF8B6A","#F5F0FF","#B7AFC8","#FF100A1E","#58466E","#ED1B1330","#00000000","#312547","#1AFFFFFF"),
        new("#26170F","#E6322118","#FFB45C","#3A783B1B","#29170A","#FF5F52","#FFF1DF","#D6B9A0","#FF1D100A","#704936","#ED2A190F","#00000000","#453022","#1AFFFFFF"),
        new("#0D201D","#E6162C28","#9EE493","#264D7148","#0D211A","#F2C14E","#E7F8EE","#A6C3B3","#FF091714","#396157","#ED10251F","#00000000","#243D36","#1AFFFFFF"),
        new("#F7F1E8","#EFFFFFFB","#C9694B","#F4DDD2","#FFFDF9","#E4A17E","#2C2B29","#766C63","#FFFCF7","#D9CDC0","#DFFFFCF7","#00000000","#E9DED2","#15000000"),
        new("#F4E7DB","#EFFFF8F2","#A94F3D","#F0CFC5","#FFFDF9","#D98C6A","#342722","#77625A","#FFF8F2","#D8BCB1","#DFFFF7F0","#00000000","#E7D7CE","#15000000"),
        new("#141B2A","#E61F2937","#56D3AD","#26365C52","#17223A","#E4A17E","#F8F5F0","#B2BED0","#FF0B1220","#5364778E","#E60B1220","#00000000","#263246","#1AFFFFFF"),
        new("#F1F0ED","#EFFFFFFF","#3E3E3C","#DDDDDA","#FFFDF9","#AAA9A3","#252523","#6D6C67","#FFFFFFFF","#D2D1CC","#EFFFFFFF","#00000000","#E2E1DC","#15000000"),
        new("#E8EEF6","#EFFFFFFF","#426AA5","#D6E1F2","#FFFDF9","#7C9CCC","#283343","#607083","#FFFBFDFF","#C8D4E2","#DFFAFDFF","#00000000","#DEE6F1","#15000000")
    ];

    private static readonly IReadOnlyDictionary<string, string> SpanishText = new Dictionary<string, string>
    {
        ["Compact"] = "Compacta",
        ["Auto click"] = "Auto clic",
        ["Behaviors"] = "Comportamientos",
        ["Record"] = "Grabar",
        ["Settings"] = "Ajustes",
        ["Interval"] = "Intervalo",
        ["Milliseconds"] = "Milisegundos",
        ["Seconds"] = "Segundos",
        ["Minutes"] = "Minutos",
        ["Repeats"] = "Repeticiones",
        ["Infinite"] = "Infinito",
        ["Mouse button"] = "Botón del mouse",
        ["Left click"] = "Clic izquierdo",
        ["Right click"] = "Clic derecho",
        ["Stop from the configured hotkey or the Stop button."] = "Detén desde el atajo o el botón Detener.",
        ["Stop from the configured hotkey or click the button again."] = "Detén desde el atajo o volviendo a hacer clic en el botón.",
        ["▶ Start autclis"] = "▶ Iniciar autclis",
        ["■ Stop autclis"] = "■ Detener autclis",
        ["▶ Start auto click"] = "▶ Iniciar auto clic",
        ["■ Stop auto click"] = "■ Detener auto clic",
        ["Stop"] = "Detener",
        ["■ Stop"] = "■ Detener",
        ["● Record"] = "● Grabar",
        ["▶ Play"] = "▶ Reproducir",
        ["▶ Playing…"] = "▶ Reproduciendo…",
        ["✕ Delete"] = "✕ Eliminar",
        ["Enter a valid interval."] = "Ingresa un intervalo válido.",
        ["The interval must be between 1 ms and 100 hours."] = "El intervalo debe estar entre 1 ms y 100 horas.",
        ["Hours"] = "Horas",
        ["Signal wait limit"] = "Límite de espera de señal",
        ["Repeats must be between 1 and 100."] = "Las repeticiones deben estar entre 1 y 100.",
        ["Set a save folder in Settings to start recording."] = "Configura una carpeta en Ajustes para grabar.",
        ["Go to Settings →"] = "Ir a Ajustes →",
        ["Language"] = "Idioma",
        ["Color palette"] = "Paleta de color",
        ["Countdown"] = "Cuenta regresiva",
        ["1 second"] = "1 segundo",
        ["2 seconds"] = "2 segundos",
        ["3 seconds"] = "3 segundos",
        ["4 seconds"] = "4 segundos",
        ["5 seconds"] = "5 segundos",
        ["6 seconds"] = "6 segundos",
        ["7 seconds"] = "7 segundos",
        ["8 seconds"] = "8 segundos",
        ["9 seconds"] = "9 segundos",
        ["10 seconds"] = "10 segundos",
        ["Save folder for recordings"] = "Carpeta para grabaciones",
        ["Browse…"] = "Examinar…",
        ["Hotkeys"] = "Atajos",
        ["Start recording"] = "Iniciar grabación",
        ["Stop recording"] = "Detener grabación",
        ["Play / stop"] = "Reproducir / detener",
        ["Files are stored locally on this device."] = "Los archivos se guardan localmente en este dispositivo.",
        ["Set hotkey"] = "Configurar atajo",
        ["Press Ctrl, Alt, Shift, or Win together with another key."] = "Pulsa Ctrl, Alt, Mayús o Win junto con otra tecla.",
        ["Cancel"] = "Cancelar",
        ["READY"] = "LISTO",
        ["RECORDING"] = "GRABANDO",
        ["SAVED"] = "GUARDADO",
        ["PLAYING"] = "REPRODUCIENDO",
        ["AUTO CLICK"] = "AUTO CLIC",
        ["HOTKEYS OK"] = "ATAJOS OK",
        ["Select a recording first."] = "Selecciona una grabación primero.",
        ["Enter an interval greater than zero."] = "Ingresa un intervalo mayor a cero.",
        ["The interval must be between 1 ms and 24 hours."] = "El intervalo debe estar entre 1 ms y 24 horas.",
        ["Repeats must be a whole number greater than zero."] = "Las repeticiones deben ser un número mayor a cero.",
        ["Name"] = "Nombre",
        ["Events"] = "Eventos",
        ["Duration"] = "Duración",
        ["Delete this recording?"] = "¿Eliminar esta grabación?",
        ["Delete"] = "Eliminar",
        ["STARTING (3)"] = "INICIANDO (3)",
        ["STARTING (2)"] = "INICIANDO (2)",
        ["STARTING (1)"] = "INICIANDO (1)",
        ["Starting (3)..."] = "Iniciando (3)...",
        ["Starting (2)..."] = "Iniciando (2)...",
        ["Starting (1)..."] = "Iniciando (1)...",
        ["Loop"] = "Bucle",
        ["Windows could not start the recording hooks."] = "Windows no pudo iniciar la captura para grabar.",
        ["Each action needs a different key combination."] = "Cada acción necesita una combinación de teclas distinta.",
        ["A combination is already used by Windows or another app."] = "Windows u otra app ya usa una de las combinaciones.",
        ["Include Ctrl, Alt, Shift, or Win before the other key."] = "Incluye Ctrl, Alt, Mayús o Win antes de la otra tecla.",
        ["Each hotkey must have exactly two keys, for example Ctrl+F6."] = "Cada atajo debe tener exactamente dos teclas, por ejemplo Ctrl+F6.",
        ["The first key must be Ctrl, Alt, Shift, or Win."] = "La primera tecla debe ser Ctrl, Alt, Mayús o Win.",
        ["Hotkey for"] = "Atajo para",
        ["auto click"] = "auto clic",
        ["start recording"] = "iniciar grabación",
        ["stop recording"] = "detener grabación",
        ["play or stop"] = "reproducir o detener",
        ["Select recording folder"] = "Selecciona la carpeta de grabaciones",
        ["The selected recording could not be opened."] = "No se pudo abrir la grabación seleccionada.",
        ["Detection"] = "Detección",
        ["Signal…"] = "Señal…",
        ["Capture signal"] = "Capturar señal",
        ["capture signal"] = "capturar señal",
        ["WAITING FOR SIGNAL"] = "ESPERANDO SEÑAL",
        ["SIGNAL DETECTED"] = "SEÑAL DETECTADA",
        ["SIGNAL NOT FOUND"] = "SEÑAL NO VISTA",
        ["SIGNAL SAVED"] = "SEÑAL GUARDADA",
        ["Bring the game window to the front, then press the hotkey."] = "Pon la ventana del juego al frente y vuelve a pulsar el atajo.",
        ["The selected area has no contrast. Select the prompt text."] = "La zona elegida no tiene contraste. Selecciona el texto del aviso.",
        ["Drag a rectangle over the prompt text, then save."] = "Arrastra un rectángulo sobre el texto del aviso y guarda.",
        ["Save"] = "Guardar",
        ["Select an area first."] = "Primero selecciona una zona.",
        ["Signals"] = "Señales",
        ["Wait point"] = "Punto de espera",
        ["When it appears:"] = "Cuando aparezca:",
        ["Wait, then continue as recorded"] = "Esperar y seguir como se grabó",
        ["Click while visible"] = "Clics mientras se vea",
        ["RECORDING + SIGNAL"] = "GRABANDO + SEÑAL",
        ["This recording has no wait points; it will play by time."] = "Esta grabación no tiene puntos de espera; se reproducirá por tiempo.",
        ["This recording already has wait points. Remove them with the Signal button first."] = "Esta grabación ya tiene puntos de espera. Quítalos primero con el botón Señal.",
        ["This recording has no pause to place a wait point; record it again marking the signal with the hotkey."] = "Esta grabación no tiene una pausa donde poner un punto de espera; grábala de nuevo marcando la señal con el atajo.",
        ["While recording, press"] = "Mientras grabas, pulsa",
        ["when what you want to wait for appears. For this recording, press it in the game now: it will be placed at the longest pause."] = "cuando aparezca lo que quieres esperar. Para esta grabación, púlsalo ahora en el juego: se colocará en la pausa más larga.",
        ["Wait points in this recording:"] = "Puntos de espera en esta grabación:",
        ["Remove all"] = "Quitar todos"
    };

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public MainWindow()
    {
        InitializeComponent();
        Topmost = true;
        LoadSettings();
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _windowSource = PresentationSource.FromVisual(this) as HwndSource;
        _windowSource?.AddHook(WindowProcedure);
        var cornerPreference = DwmwcpRound;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DwmwaWindowCornerPreference, ref cornerPreference, sizeof(int));
        ApplyLanguage();
        SetCompactMode(_compactMode, false);
        ApplyHotkeys();
        RefreshRecordingsView();
        SetupGridViewConstraints();
        DataObject.AddPastingHandler(IntervalValueBox, IntervalBox_Pasting);
        DataObject.AddPastingHandler(RepeatBox, NumericBox_Pasting);
        if (PlayRepeatBox is not null) DataObject.AddPastingHandler(PlayRepeatBox, NumericBox_Pasting);
        DataObject.AddPastingHandler(SignalWaitBox, NumericBox_Pasting);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void CompactToggleSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isUpdatingCompactSwitch) SetCompactMode(CompactToggleSwitch.IsChecked == true);
    }

    private void CompactRestoreSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isUpdatingCompactSwitch) SetCompactMode(CompactRestoreSwitch.IsChecked == true);
    }

    private void SetCompactMode(bool compact, bool save = true)
    {
        _compactMode = compact;
        FullContent.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        CompactContent.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        MinWidth = 440;
        MinHeight = compact ? 90 : 420;
        Width = 440;
        Height = compact ? 90 : 420;
        _isUpdatingCompactSwitch = true;
        CompactToggleSwitch.IsChecked = compact;
        CompactRestoreSwitch.IsChecked = compact;
        _isUpdatingCompactSwitch = false;
        SetAutoClickRunningState(_isAutoClicking);
        CompactStatusText.Text = StatusText.Text;
        if (save && _windowSource is not null) SaveSettings();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        SaveSettings();
        StopAutomation();
        _recorder.Dispose();
        if (_windowSource is not null)
        {
            _windowSource.RemoveHook(WindowProcedure);
            for (var id = AutoClickHotkeyId; id <= SignalHotkeyId; id++) NativeAutomation.UnregisterHotKey(_windowSource.Handle, id);
        }
    }

    private IntPtr WindowProcedure(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != NativeAutomation.WmHotkey) return IntPtr.Zero;

        // If macro playback is currently active and this hotkey came from synthetic/injected input, ignore it!
        if (NativeAutomation.IsPlaying)
        {
            var vk = (lParam.ToInt32() >> 16) & 0xFFFF;
            if (NativeAutomation.GetMessageExtraInfo() == (IntPtr)NativeAutomation.AutclisExtraInfo || !NativeAutomation.IsKeyPhysicallyDown(vk))
            {
                handled = true;
                return IntPtr.Zero;
            }
        }

        handled = true;
        switch (wParam.ToInt32())
        {
            case AutoClickHotkeyId: ToggleAutoClick(); break;
            case RecordHotkeyId: ToggleRecording(); break;
            case StopRecordHotkeyId: StopRecording(); break;
            case PlayHotkeyId: TogglePlayback(); break;
            case SignalHotkeyId: OnSignalHotkey(); break;
        }
        return IntPtr.Zero;
    }

    private void AutoClickButton_Click(object sender, RoutedEventArgs e) => ToggleAutoClick();

    private void ToggleAutoClick()
    {
        if (_automationCancellation is not null) { StopAutomation(); return; }
        if (!TryReadClickSettings(out var interval, out var repetitions, out var rightButton)) return;
        _ = StartAutoClickAsync(interval, repetitions, rightButton);
    }

    private bool TryReadClickSettings(out TimeSpan interval, out int? repetitions, out bool rightButton)
    {
        interval = TimeSpan.Zero;
        repetitions = null;
        rightButton = ClickButtonBox.SelectedIndex == 1;

        try
        {
            if (!double.TryParse(IntervalValueBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) || value <= 0)
            {
                ShowError("Enter an interval greater than zero.");
                return false;
            }

            var max = MaxIntervalValue(IntervalUnitBox.SelectedIndex);
            if (value > max)
            {
                value = max;
                IntervalValueBox.Text = max.ToString(CultureInfo.CurrentCulture);
            }

            interval = IntervalUnitBox.SelectedIndex switch
            {
                1 => TimeSpan.FromSeconds(value),
                2 => TimeSpan.FromMinutes(value),
                3 => TimeSpan.FromHours(value),
                _ => TimeSpan.FromMilliseconds(value)
            };

            if (interval < TimeSpan.FromMilliseconds(1) || interval > TimeSpan.FromHours(100))
            {
                ShowError("The interval must be between 1 ms and 100 hours.");
                return false;
            }
        }
        catch
        {
            ShowError("Enter a valid interval.");
            return false;
        }

        if (!InfiniteCheck.IsChecked.GetValueOrDefault())
        {
            if (!int.TryParse(RepeatBox.Text, out var count) || count < 1)
            {
                ShowError("Repeats must be between 1 and 100.");
                return false;
            }
            if (count > 100)
            {
                count = 100;
                RepeatBox.Text = "100";
            }
            repetitions = count;
        }
        return true;
    }

    private async Task StartAutoClickAsync(TimeSpan interval, int? repetitions, bool rightButton)
    {
        var cancellation = new CancellationTokenSource();
        _automationCancellation = cancellation;
        _isAutoClicking = true;
        SetAutoClickRunningState(true);
        try
        {
            var countdown = GetCountdownSeconds();
            for (int sec = countdown; sec >= 1; sec--)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                SetStatus($"STARTING ({sec})");
                await Task.Delay(1000, cancellation.Token);
            }

            cancellation.Token.ThrowIfCancellationRequested();
            SetStatus("AUTO CLICK");

            await RunOnTimingThread(() =>
            {
                // Clicks are scheduled against a clock instead of chaining delays, so the interval
                // does not drift and is not rounded up to the ~15.6 ms Windows timer tick.
                var clock = Stopwatch.StartNew();
                var intervalMs = interval.TotalMilliseconds;
                var next = 0.0;
                var run = 0;
                while (!cancellation.IsCancellationRequested && (!repetitions.HasValue || run < repetitions.Value))
                {
                    NativeAutomation.Click(rightButton);
                    run++;
                    next += intervalMs;
                    // If the system stalled, resume from now instead of firing a catch-up burst.
                    if (clock.Elapsed.TotalMilliseconds - next > intervalMs) next = clock.Elapsed.TotalMilliseconds;
                    NativeAutomation.WaitUntil(clock, next, cancellation.Token);
                }
            }, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_automationCancellation, cancellation))
            {
                _automationCancellation = null;
                _isAutoClicking = false;
                SetAutoClickRunningState(false);
                SetStatus("READY");
            }
            cancellation.Dispose();
        }
    }

    /// <summary>
    /// Runs timing-sensitive work on a dedicated thread with 1 ms timer resolution, so waits are
    /// accurate and never block the UI or a thread-pool worker.
    /// </summary>
    private static Task RunOnTimingThread(Action work, CancellationToken token) =>
        Task.Factory.StartNew(() =>
        {
            using var timer = NativeAutomation.HighResolutionTimer();
            work();
        }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void RecordButton_Click(object sender, RoutedEventArgs e) => ToggleRecording();

    private void ToggleRecording()
    {
        if (_recorder.IsRecording || _isRecordingStarting) StopRecording(); else _ = StartRecordingAsync();
    }

    private async Task StartRecordingAsync()
    {
        if (_recorder.IsRecording || _isRecordingStarting) return;
        if (string.IsNullOrEmpty(_recordingFolder) || !Directory.Exists(_recordingFolder))
        {
            ShowError(T("Set a save folder in Settings to start recording."));
            return;
        }
        StopAutomation();

        var cancellation = new CancellationTokenSource();
        _automationCancellation = cancellation;
        _isRecordingStarting = true;
        UpdateRecordButtonState(true);

        try
        {
            var countdown = GetCountdownSeconds();
            for (int sec = countdown; sec >= 1; sec--)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                SetStatus($"STARTING ({sec})");
                await Task.Delay(1000, cancellation.Token);
            }

            cancellation.Token.ThrowIfCancellationRequested();
            _pendingCaptures.Clear();
            _recorder.Start();
            SetStatus("RECORDING");
        }
        catch (OperationCanceledException)
        {
            UpdateRecordButtonState(false);
            SetStatus("READY");
        }
        catch (Exception ex)
        {
            UpdateRecordButtonState(false);
            SetStatus("READY");
            ShowError(ex.Message);
        }
        finally
        {
            _isRecordingStarting = false;
            if (ReferenceEquals(_automationCancellation, cancellation))
                _automationCancellation = null;
            cancellation.Dispose();
        }
    }

    /// <summary>
    /// Removes the trailing stop-hotkey presses and unfinished presses from a recording.
    /// Returns the timestamp of the first removed event (the moment the user started stopping the
    /// recording), or -1 if nothing was removed.
    /// </summary>
    private long SanitizeEvents(List<MacroEvent> events)
    {
        if (events.Count == 0) return -1;

        var hotkeyVks = new HashSet<int>
        {
            16, 17, 18, 91, 92, // Shift, Ctrl, Alt, LWin, RWin
            160, 161, 162, 163, 164, 165 // LShift, RShift, LCtrl, RCtrl, LAlt, RAlt
        };

        void AddHotkeyVk(string? hotkeyText)
        {
            if (string.IsNullOrWhiteSpace(hotkeyText)) return;
            try
            {
                var (_, vk) = ParseHotkey(hotkeyText);
                hotkeyVks.Add((int)vk);
            }
            catch
            {
                // An invalid hotkey text simply has no key to strip from the recording.
            }
        }

        AddHotkeyVk(AutoHotkeyBox?.Text);
        AddHotkeyVk(RecordHotkeyBox?.Text);
        AddHotkeyVk(StopRecordHotkeyBox?.Text);
        AddHotkeyVk(PlayHotkeyBox?.Text);
        AddHotkeyVk(SignalHotkeyBox?.Text);

        return MacroCleanup.TrimStopSequence(events, hotkeyVks);
    }

    private void StopRecording()
    {
        if (_isRecordingStarting)
        {
            _automationCancellation?.Cancel();
            _isRecordingStarting = false;
            UpdateRecordButtonState(false);
            SetStatus("READY");
            return;
        }
        if (!_recorder.IsRecording) return;
        _events = _recorder.Stop();
        var captures = _pendingCaptures.ToList();
        _pendingCaptures.Clear();
        // The signal hotkey used mid-recording must not be replayed.
        if (captures.Count > 0) RemoveSignalHotkeyPresses(_events);
        var cut = SanitizeEvents(_events);
        // Keep the pause between the last action and the stop hotkey/button: it is part of the
        // behavior (e.g. waiting for a reward animation before the next loop starts).
        _macroDurationMs = cut >= 0 ? cut : _recorder.StopTimestampMs;
        UpdateRecordButtonState(false);
        SetStatus("READY");
        if (_events.Count > 0 && !string.IsNullOrEmpty(_recordingFolder) && Directory.Exists(_recordingFolder))
        {
            var name = $"Recording_{DateTime.Now:yyyy-MM-dd_HHmmss}";
            var path = Path.Combine(_recordingFolder, $"{name}.autclis");
            var document = new MacroFile { Name = name, CreatedAt = DateTimeOffset.Now, DurationMs = _macroDurationMs, Events = _events };
            _macroFilePath = null;
            _macroWaitPoints = [];
            UpdateSignalButton();
            string? savedPath = null;
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(document, _jsonOptions));
                savedPath = path;
                SetStatus("SAVED");
            }
            catch (Exception ex) { ShowError(ex.Message); }
            RefreshRecordingsView(savedPath);
            if (savedPath is not null && captures.Count > 0)
            {
                var recorded = _events.ToList();
                Dispatcher.BeginInvoke(() => _ = ConfigureCapturedWaitPointsAsync(savedPath, recorded, captures));
            }
        }
    }

    private void PlayButton_Click(object sender, RoutedEventArgs e) => TogglePlayback();

    private void TogglePlayback()
    {
        if (_automationCancellation is not null) { StopAutomation(); return; }
        if (_recorder.IsRecording) StopRecording();
        if (_events.Count == 0) { ShowError("Select a recording first."); return; }

        int? repetitions = null;
        if (PlayInfiniteCheck is not null && !PlayInfiniteCheck.IsChecked.GetValueOrDefault())
        {
            if (!int.TryParse(PlayRepeatBox?.Text, out var count) || count < 1)
            {
                ShowError("Repeats must be between 1 and 100.");
                return;
            }
            if (count > 100)
            {
                count = 100;
                PlayRepeatBox!.Text = "100";
            }
            repetitions = count;
        }

        _ = PlayAsync(repetitions);
    }

    private async Task PlayAsync(int? repetitions)
    {
        var cancellation = new CancellationTokenSource();
        _automationCancellation = cancellation;
        SetPlayRunningState(true);
        var eventsToPlay = _events.OrderBy(item => item.TimestampMs).ToList();
        var lastEventMs = eventsToPlay.Count == 0 ? 0 : eventsToPlay[^1].TimestampMs;
        // Files with a stored duration already include the user's final pause; older files keep the
        // previous fixed 50 ms gap between loops.
        var cycleMs = _macroDurationMs > lastEventMs ? _macroDurationMs : lastEventMs + 50;

        DetectionPlan? plan = null;
        if (DetectionSwitch?.IsChecked == true)
        {
            if (_macroWaitPoints.Count == 0) ShowError("This recording has no wait points; it will play by time.");
            else plan = DetectionPlan.Build(eventsToPlay, _macroWaitPoints);
        }
        try
        {
            var countdown = GetCountdownSeconds();
            for (int sec = countdown; sec >= 1; sec--)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                SetStatus($"STARTING ({sec})");
                await Task.Delay(1000, cancellation.Token);
            }

            cancellation.Token.ThrowIfCancellationRequested();
            SetStatus("PLAYING");
            NativeAutomation.IsPlaying = true;

            var signalWaitMs = GetSignalWaitMs();
            await RunOnTimingThread(() =>
            {
                if (plan is not null)
                {
                    var runner = new DetectionRunner
                    {
                        WaitTimeoutMs = signalWaitMs,
                        Status = text => Dispatcher.BeginInvoke(() =>
                        {
                            if (ReferenceEquals(_automationCancellation, cancellation)) SetStatus(text);
                        })
                    };
                    runner.Run(plan, cycleMs, repetitions, cancellation.Token);
                    return;
                }
                var loopCount = 0;
                while (!cancellation.IsCancellationRequested && (!repetitions.HasValue || loopCount < repetitions.Value))
                {
                    var clock = Stopwatch.StartNew();
                    foreach (var item in eventsToPlay)
                    {
                        NativeAutomation.WaitUntil(clock, item.TimestampMs, cancellation.Token);
                        NativeAutomation.Play(item);
                    }
                    NativeAutomation.ReleaseAllHeldInputs();
                    loopCount++;
                    if (!repetitions.HasValue || loopCount < repetitions.Value)
                        NativeAutomation.WaitUntil(clock, cycleMs, cancellation.Token);
                }
            }, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        finally
        {
            NativeAutomation.IsPlaying = false;
            NativeAutomation.ReleaseAllHeldInputs();
            if (ReferenceEquals(_automationCancellation, cancellation))
            {
                _automationCancellation = null;
                SetPlayRunningState(false);
                SetStatus("READY");
            }
            cancellation.Dispose();
        }
    }

    private void StopAll_Click(object sender, RoutedEventArgs e)
    {
        StopAutomation();
        StopRecording();
    }

    private void StopAutomation()
    {
        _automationCancellation?.Cancel();
        _automationCancellation = null;
        _isAutoClicking = false;
        NativeAutomation.IsPlaying = false;
        NativeAutomation.ReleaseAllHeldInputs();
        SetAutoClickRunningState(false);
        SetPlayRunningState(false);
        if (!_recorder.IsRecording && !_isRecordingStarting) SetStatus("READY");
    }

    private void SetPlayRunningState(bool isRunning)
    {
        if (PlayButton is null) return;
        PlayButton.Content = isRunning ? T("■ Stop") : T("▶ Play");
        PlayButton.SetResourceReference(BackgroundProperty, isRunning ? "SecondarySurface" : "Accent");
        PlayButton.SetResourceReference(ForegroundProperty, isRunning ? "Ink" : "OnAccent");
    }

    private void InfiniteCheck_Changed(object sender, RoutedEventArgs e)
    {
        RepeatBox.IsEnabled = !InfiniteCheck.IsChecked.GetValueOrDefault();
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void PlayInfiniteCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (PlayRepeatBox is not null)
            PlayRepeatBox.IsEnabled = !PlayInfiniteCheck.IsChecked.GetValueOrDefault();
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void SetupGridViewConstraints()
    {
        if (RecordingsList?.View is not GridView gridView || gridView.Columns.Count < 3) return;
        var descriptor = DependencyPropertyDescriptor.FromProperty(GridViewColumn.WidthProperty, typeof(GridViewColumn));
        if (descriptor is null) return;
        foreach (var col in gridView.Columns)
            descriptor.AddValueChanged(col, (_, _) => AdjustGridViewColumns());
        RecordingsList.SizeChanged += (_, _) => AdjustGridViewColumns();
    }

    private void AdjustGridViewColumns()
    {
        if (_isAdjustingColumns) return;
        if (RecordingsList?.View is not GridView gridView || gridView.Columns.Count < 3) return;
        _isAdjustingColumns = true;
        try
        {
            var available = RecordingsList.ActualWidth;
            if (available < 200) return;

            const double minCol0 = 75;  // Nombre
            const double minCol1 = 70;  // Eventos
            const double minCol2 = 80;  // Duración

            var col0 = gridView.Columns[0];
            var col1 = gridView.Columns[1];
            var col2 = gridView.Columns[2];

            // 1. Enforce min width on Nombre
            if (col0.Width < minCol0) col0.Width = minCol0;

            // 2. Enforce min width on Eventos
            if (col1.Width < minCol1) col1.Width = minCol1;

            // 3. Ensure Nombre + Eventos leave room for Duración (minCol2)
            var maxFirstTwo = available - minCol2;
            if (col0.Width + col1.Width > maxFirstTwo)
            {
                if (col0.Width > maxFirstTwo - minCol1)
                    col0.Width = Math.Max(minCol0, maxFirstTwo - col1.Width);
                if (col0.Width + col1.Width > maxFirstTwo)
                    col1.Width = Math.Max(minCol1, maxFirstTwo - col0.Width);
            }

            // 4. Duración always fills the remaining space to the right border
            var remaining = available - (col0.Width + col1.Width);
            col2.Width = Math.Max(minCol2, remaining);
        }
        finally { _isAdjustingColumns = false; }
    }

    private void SetAutoClickRunningState(bool isRunning)
    {
        var content = isRunning ? T("■ Stop autclis") : T("▶ Start autclis");
        var bgResource = isRunning ? "SecondarySurface" : "Accent";
        var fgResource = isRunning ? "Ink" : "OnAccent";

        if (AutoClickButton is not null)
        {
            AutoClickButton.Content = content;
            AutoClickButton.SetResourceReference(BackgroundProperty, bgResource);
            AutoClickButton.SetResourceReference(ForegroundProperty, fgResource);
        }

        if (CompactAutoClickButton is not null)
        {
            CompactAutoClickButton.Content = content;
            CompactAutoClickButton.SetResourceReference(BackgroundProperty, bgResource);
            CompactAutoClickButton.SetResourceReference(ForegroundProperty, fgResource);
        }
    }

    private void UpdateRecordButtonState(bool isRecording)
    {
        if (RecordButtonText is not null) RecordButtonText.Text = isRecording ? T("Stop") : T("Record");
        if (RecordButtonIcon is not null) RecordButtonIcon.Visibility = isRecording ? Visibility.Collapsed : Visibility.Visible;
        if (RecordButtonStopIcon is not null) RecordButtonStopIcon.Visibility = isRecording ? Visibility.Visible : Visibility.Collapsed;
    }

    private static readonly Regex NumericRegex = new(@"^[0-9]+$");
    private static readonly Regex IntervalRegex = new(@"^[0-9]+([.,][0-9]*)?$");

    private void NumberBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !NumericRegex.IsMatch(e.Text);
    }

    private void NumericBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(typeof(string)))
        {
            var text = (string)e.DataObject.GetData(typeof(string))!;
            if (!NumericRegex.IsMatch(text)) e.CancelCommand();
        }
        else e.CancelCommand();
    }

    private void IntervalBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            var current = textBox.Text;
            var selectionStart = textBox.SelectionStart;
            var selectionLength = textBox.SelectionLength;
            var prospective = current.Remove(selectionStart, selectionLength).Insert(selectionStart, e.Text);
            e.Handled = !IntervalRegex.IsMatch(prospective);
        }
    }

    private void IntervalBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(typeof(string)))
        {
            var text = (string)e.DataObject.GetData(typeof(string))!;
            if (!IntervalRegex.IsMatch(text)) e.CancelCommand();
        }
        else e.CancelCommand();
    }

    private void RepeatBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(RepeatBox.Text, out var value) || value < 1)
            RepeatBox.Text = "1";
        else if (value > 100)
            RepeatBox.Text = "100";
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void PlayRepeatBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (PlayRepeatBox is null) return;
        if (!int.TryParse(PlayRepeatBox.Text, out var value) || value < 1)
            PlayRepeatBox.Text = "1";
        else if (value > 100)
            PlayRepeatBox.Text = "100";
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void IntervalBox_LostFocus(object sender, RoutedEventArgs e)
    {
        ClampIntervalValue();
    }

    private void IntervalUnitBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isLoadingSettings && IntervalValueBox is not null)
            ClampIntervalValue();
    }

    private void ClampIntervalValue()
    {
        if (IntervalValueBox is null || IntervalUnitBox is null) return;
        if (!double.TryParse(IntervalValueBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) || value <= 0)
        {
            IntervalValueBox.Text = "100";
            return;
        }
        var max = MaxIntervalValue(IntervalUnitBox.SelectedIndex);
        if (value > max) IntervalValueBox.Text = max.ToString(CultureInfo.CurrentCulture);
    }

    /// <summary>Largest interval value per unit: 10000 ms, or 100 seconds/minutes/hours.</summary>
    private static double MaxIntervalValue(int unitIndex) => unitIndex is 1 or 2 or 3 ? 100.0 : 10000.0;

    // --- Signal wait limit ---

    private const int MaxSignalWaitValue = 999;

    private void SignalWaitBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(SignalWaitBox.Text, out var value) || value < 1) SignalWaitBox.Text = "1";
        else if (value > MaxSignalWaitValue) SignalWaitBox.Text = MaxSignalWaitValue.ToString(CultureInfo.InvariantCulture);
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void SignalWaitUnitBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    /// <summary>How long detection playback waits for each signal before retrying (from Settings).</summary>
    private double GetSignalWaitMs()
    {
        var value = int.TryParse(SignalWaitBox?.Text, out var parsed) ? Math.Clamp(parsed, 1, MaxSignalWaitValue) : 30;
        return (SignalWaitUnitBox?.SelectedIndex ?? 0) switch
        {
            1 => TimeSpan.FromMinutes(value).TotalMilliseconds,
            2 => TimeSpan.FromHours(value).TotalMilliseconds,
            _ => TimeSpan.FromSeconds(value).TotalMilliseconds
        };
    }

    private string T(string text) => LanguageBox is not null ? Translate(text, LanguageBox.SelectedIndex == 1) : text;

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyTheme(ThemeBox.SelectedIndex);
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyLanguage();
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void CountdownBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private int GetCountdownSeconds()
    {
        if (CountdownBox is not null && CountdownBox.SelectedIndex >= 0)
            return Math.Clamp(CountdownBox.SelectedIndex + 1, 1, 10);
        return 3;
    }

    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source == MainTabControl && _windowSource is not null) ApplyLanguage();
    }

    private static void SetThemeBrush(string key, string value)
    {
        Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)!);
    }

    private static void ApplyTheme(int selectedIndex)
    {
        var theme = ThemePalettes[Math.Clamp(selectedIndex, 0, ThemePalettes.Length - 1)];
        SetThemeBrush("Surface", theme.Surface);
        SetThemeBrush("Card", theme.Card);
        SetThemeBrush("Accent", theme.Accent);
        SetThemeBrush("AccentSoft", theme.AccentSoft);
        SetThemeBrush("OnAccent", theme.OnAccent);
        SetThemeBrush("Clay", theme.Clay);
        SetThemeBrush("Ink", theme.Ink);
        SetThemeBrush("Muted", theme.Muted);
        SetThemeBrush("Field", theme.Field);
        SetThemeBrush("Hairline", theme.Hairline);
        SetThemeBrush("TitleSurface", theme.TitleSurface);
        SetThemeBrush("CloseSurface", theme.CloseSurface);
        SetThemeBrush("SecondarySurface", theme.SecondarySurface);
        SetThemeBrush("WindowHover", theme.WindowHover);
    }

    private void ApplyLanguage()
    {
        if (LanguageBox is null) return;
        bool spanish = LanguageBox.SelectedIndex == 1;
        ApplyLanguageTo(this, spanish);
        if (IntervalUnitBox is not null) TranslateComboItems(IntervalUnitBox, spanish);
        if (ClickButtonBox is not null) TranslateComboItems(ClickButtonBox, spanish);
        if (CountdownBox is not null) TranslateComboItems(CountdownBox, spanish);
        if (SignalModeBox is not null) TranslateComboItems(SignalModeBox, spanish);
        if (SignalWaitUnitBox is not null) TranslateComboItems(SignalWaitUnitBox, spanish);
        TranslateRecordingColumns(spanish);
        Title = "autclis";
        SetAutoClickRunningState(_isAutoClicking);
        UpdateRecordButtonState(_recorder.IsRecording);
        SetPlayRunningState(NativeAutomation.IsPlaying || (_automationCancellation is not null && !_isAutoClicking && !_isRecordingStarting));
        UpdateSignalButton();
    }

    private void TranslateComboItems(ComboBox? box, bool spanish)
    {
        if (box is null) return;
        var saved = box.SelectedIndex;
        _isLoadingSettings = true;
        for (int i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is ComboBoxItem item && item.Content is string content)
                item.Content = Translate(content, spanish);
        }
        if (saved >= 0) { box.SelectedIndex = -1; box.SelectedIndex = saved; }
        _isLoadingSettings = false;
    }

    private void TranslateRecordingColumns(bool spanish)
    {
        if (RecordingsList?.View is not System.Windows.Controls.GridView gridView) return;
        foreach (var col in gridView.Columns)
        {
            if (col.Header is string header)
                col.Header = Translate(header, spanish);
        }
    }

    private static void ApplyLanguageTo(DependencyObject root, bool spanish)
    {
        // Skip dynamically managed buttons and the language selector
        if (root is FrameworkElement fe && (fe.Name is "LanguageBox" or "AutoClickButton" or "CompactAutoClickButton" or "RecordButton" or "PlayButton" or "SignalButton"))
            return;

        if (root is TextBlock textBlock) textBlock.Text = Translate(textBlock.Text, spanish);
        if (root is ContentControl contentControl && contentControl.Content is string content)
            contentControl.Content = Translate(content, spanish);
        if (root is HeaderedContentControl headerControl && headerControl.Header is string header)
            headerControl.Header = Translate(header, spanish);

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            ApplyLanguageTo(VisualTreeHelper.GetChild(root, index), spanish);
    }

    private static string Translate(string source, bool spanish)
    {
        if (source.StartsWith("STARTING (") && source.EndsWith(")"))
        {
            var num = source[10..^1];
            return spanish ? $"INICIANDO ({num})" : source;
        }
        if (source.StartsWith("INICIANDO (") && source.EndsWith(")"))
        {
            var num = source[11..^1];
            return spanish ? source : $"STARTING ({num})";
        }
        // Message with a variable part: "The key 'X' is not valid."
        const string keyPrefixEn = "The key '", keySuffixEn = "' is not valid.", keyPrefixEs = "La tecla '", keySuffixEs = "' no es válida.";
        if (source.StartsWith(keyPrefixEn) && source.EndsWith(keySuffixEn))
            return spanish ? keyPrefixEs + source[keyPrefixEn.Length..^keySuffixEn.Length] + keySuffixEs : source;
        if (source.StartsWith(keyPrefixEs) && source.EndsWith(keySuffixEs))
            return spanish ? source : keyPrefixEn + source[keyPrefixEs.Length..^keySuffixEs.Length] + keySuffixEn;
        if (spanish) return SpanishText.TryGetValue(source, out var translation) ? translation : source;
        foreach (var pair in SpanishText)
            if (pair.Value == source) return pair.Key;
        return source;
    }

    // --- Recording folder management ---

    private sealed class RecordingEntry
    {
        public string Name { get; init; } = "";
        public int Events { get; init; }
        public string Duration { get; init; } = "";
        public string FilePath { get; init; } = "";
        public override string ToString() => $"{Name}  ·  {Events} events  ·  {Duration}";
    }

    private void RefreshRecordingsView(string? selectPath = null)
    {
        bool hasFolder = !string.IsNullOrEmpty(_recordingFolder) && Directory.Exists(_recordingFolder);
        RecordButton.IsEnabled = hasFolder;
        if (!hasFolder)
        {
            NoFolderPanel.Visibility = Visibility.Visible;
            RecordingsList.Visibility = Visibility.Collapsed;
            return;
        }
        NoFolderPanel.Visibility = Visibility.Collapsed;
        RecordingsList.Visibility = Visibility.Visible;
        var items = new List<RecordingEntry>();
        foreach (var file in Directory.GetFiles(_recordingFolder!, "*.autclis").Concat(Directory.GetFiles(_recordingFolder!, "*.json")))
        {
            try
            {
                var doc = JsonSerializer.Deserialize<MacroFile>(File.ReadAllText(file));
                if (doc?.Events.Count > 0)
                {
                    var cut = SanitizeEvents(doc.Events);
                    if (doc.Events.Count == 0) continue;
                    if (doc.DurationMs <= 0 && cut >= 0) doc.DurationMs = cut;
                    items.Add(new RecordingEntry
                    {
                        Name = Path.GetFileNameWithoutExtension(file),
                        Events = doc.Events.Count,
                        Duration = $"{doc.EffectiveDurationMs / 1000.0:0.0}s",
                        FilePath = file
                    });
                }
            }
            catch (Exception ex)
            {
                // A damaged or foreign file is left out of the list, but recorded for diagnosis.
                App.LogError(new InvalidDataException($"Could not read recording '{file}'.", ex));
            }
        }
        var sorted = items.OrderByDescending(r => r.FilePath).ToList();
        RecordingsList.ItemsSource = sorted;
        var requested = selectPath is null ? null : sorted.FirstOrDefault(item => item.FilePath == selectPath);
        if (requested is not null) RecordingsList.SelectedItem = requested;
        else if (sorted.Count > 0 && RecordingsList.SelectedIndex < 0)
        {
            RecordingsList.SelectedIndex = 0;
        }
    }

    private void RecordingsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RecordingsList.SelectedItem is not RecordingEntry entry) return;
        // Clear first: if the file cannot be loaded, Play must not silently replay the previous recording.
        _events = [];
        _macroDurationMs = 0;
        _macroName = "";
        _macroFilePath = null;
        _macroWaitPoints = [];
        try
        {
            var doc = JsonSerializer.Deserialize<MacroFile>(File.ReadAllText(entry.FilePath));
            if (doc?.Events.Count > 0)
            {
                var cut = SanitizeEvents(doc.Events);
                _events = doc.Events.OrderBy(item => item.TimestampMs).ToList();
                _macroDurationMs = doc.DurationMs > 0 ? doc.DurationMs : Math.Max(cut, 0);
                _macroName = entry.Name;
                _macroFilePath = entry.FilePath;
                _macroWaitPoints = doc.WaitPoints.Where(point => point.IsValid).OrderBy(point => point.TimestampMs).ToList();
                // First detection version stored a single signal: place it at the longest pause, clicking while visible.
                var legacy = new WaitPoint { Mode = WaitMode.ClickWhileVisible, Signal = doc.Signal ?? new DetectionSignal() };
                if (_macroWaitPoints.Count == 0 && legacy.IsValid && DetectionPlan.FindLongestPause(_events) is { } gate)
                {
                    legacy.TimestampMs = gate;
                    _macroWaitPoints = [legacy];
                }
            }
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            ShowError("The selected recording could not be opened.");
        }
        UpdateSignalButton();
    }

    private void GoToSettings_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 2;

    private void DeleteRecording_Click(object sender, RoutedEventArgs e)
    {
        if (RecordingsList.SelectedItem is not RecordingEntry entry) return;
        ShowConfirmation($"{T("Delete this recording?")} \"{entry.Name}\"", () =>
        {
            try
            {
                File.Delete(entry.FilePath);
                if (entry.Name == _macroName) { _events.Clear(); _macroName = ""; _macroDurationMs = 0; _macroFilePath = null; _macroWaitPoints = []; UpdateSignalButton(); }
                RefreshRecordingsView();
            }
            catch (Exception ex) { ShowError(ex.Message); }
        });
    }

    private void BrowseFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = T("Select recording folder") };
        if (dialog.ShowDialog(this) != true) return;
        _recordingFolder = dialog.FolderName;
        RecordingFolderBox.Text = _recordingFolder;
        SaveSettings();
        RefreshRecordingsView();
    }

    // --- Detection signal ---

    private void DetectionSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_windowSource is not null && !_isLoadingSettings) SaveSettings();
    }

    private void UpdateSignalButton()
    {
        if (SignalButton is null) return;
        var count = _macroWaitPoints.Count;
        SignalButton.Content = count == 0 ? T("Signal…") : $"{T("Signals")} ({count})";
    }

    private void SignalButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_macroFilePath)) { ShowError("Select a recording first."); return; }
        var hotkey = SignalHotkeyBox.Text;
        if (_macroWaitPoints.Count == 0)
            ShowError($"{T("While recording, press")} {hotkey} {T("when what you want to wait for appears. For this recording, press it in the game now: it will be placed at the longest pause.")}", 12);
        else
        {
            var path = _macroFilePath;
            ShowConfirmation($"{T("Wait points in this recording:")} {_macroWaitPoints.Count}.", () => SaveWaitPoints(path, []), "Remove all");
        }
    }

    private void OnSignalHotkey()
    {
        if (_isRecordingStarting || IsCropSessionOpen) return;
        if (_recorder.IsRecording) { MarkSignalWhileRecording(); return; }
        // Deferred so the crop dialog does not open inside the window procedure.
        Dispatcher.BeginInvoke(() => _ = CaptureSignalForSelectedRecordingAsync());
    }

    /// <summary>
    /// Signal hotkey while recording: capture the game window now and mark this moment as a wait point,
    /// without interrupting the recording. The signal is cropped when the recording stops.
    /// </summary>
    private void MarkSignalWhileRecording()
    {
        if (!ScreenDetector.TryGetTargetClient(out var client)) { ShowError("Bring the game window to the front, then press the hotkey."); return; }
        var timestamp = _recorder.ElapsedMs;
        var frame = ScreenDetector.Capture(client.X, client.Y, client.Width, client.Height);
        _pendingCaptures.Add(new PendingCapture(timestamp, frame, client));
        SetStatus("RECORDING + SIGNAL");
    }

    /// <summary>After recording: one crop per marked moment (in the crop panel); the chosen ones become wait points.</summary>
    private async Task ConfigureCapturedWaitPointsAsync(string path, List<MacroEvent> events, List<PendingCapture> captures)
    {
        try
        {
            var points = new List<WaitPoint>();
            var ordered = captures.OrderBy(capture => capture.TimestampMs).ToList();
            for (var index = 0; index < ordered.Count; index++)
            {
                var capture = ordered[index];
                var next = index + 1 < ordered.Count ? ordered[index + 1].TimestampMs : long.MaxValue;
                var segment = events.Where(item => item.TimestampMs < next).ToList();
                var header = $"{T("Wait point")} {index + 1}/{ordered.Count} · {capture.TimestampMs / 1000.0:0.0} s";
                var point = await AskForWaitPointAsync(capture.Frame, capture.Client, capture.TimestampMs, header, DetectionPlan.SuggestMode(segment, capture.TimestampMs));
                if (point is not null) points.Add(point);
            }
            await EndCropSessionAsync();
            if (points.Count > 0 && SaveWaitPoints(path, points)) SetStatus("SIGNAL SAVED");
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            await EndCropSessionAsync();
        }
    }

    /// <summary>
    /// Signal hotkey outside recording, for a recording without wait points: the signal is placed at the
    /// recording's longest pause.
    /// </summary>
    private async Task CaptureSignalForSelectedRecordingAsync()
    {
        if (string.IsNullOrEmpty(_macroFilePath) || !File.Exists(_macroFilePath)) { ShowError("Select a recording first."); return; }
        if (_macroWaitPoints.Count > 0) { ShowError("This recording already has wait points. Remove them with the Signal button first."); return; }
        if (DetectionPlan.FindLongestPause(_events) is not { } gate) { ShowError("This recording has no pause to place a wait point; record it again marking the signal with the hotkey."); return; }
        if (!ScreenDetector.TryGetTargetClient(out var client)) { ShowError("Bring the game window to the front, then press the hotkey."); return; }

        var frame = ScreenDetector.Capture(client.X, client.Y, client.Width, client.Height);
        StopAutomation();
        var path = _macroFilePath;
        try
        {
            var header = $"{T("Wait point")} · {gate / 1000.0:0.0} s";
            var point = await AskForWaitPointAsync(frame, client, gate, header, DetectionPlan.SuggestMode(_events, gate));
            await EndCropSessionAsync();
            if (point is not null && SaveWaitPoints(path, [point])) SetStatus("SIGNAL SAVED");
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            await EndCropSessionAsync();
        }
    }

    /// <summary>Stores the wait points inside a recording file (an empty list removes them).</summary>
    private bool SaveWaitPoints(string path, List<WaitPoint> points)
    {
        try
        {
            var document = JsonSerializer.Deserialize<MacroFile>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty recording file.");
            document.WaitPoints = points;
            document.Signal = null;
            File.WriteAllText(path, JsonSerializer.Serialize(document, _jsonOptions));
            if (path == _macroFilePath)
            {
                _macroWaitPoints = points.OrderBy(point => point.TimestampMs).ToList();
                UpdateSignalButton();
            }
            return true;
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            ShowError(ex.Message);
            return false;
        }
    }

    /// <summary>Removes presses of the signal hotkey (key and its modifier) from a recording.</summary>
    private void RemoveSignalHotkeyPresses(List<MacroEvent> events)
    {
        try
        {
            var (modifier, key) = ParseHotkey(SignalHotkeyBox.Text);
            var modifierKeys = modifier switch
            {
                NativeAutomation.HotkeyModifiers.Control => new HashSet<int> { 17, 162, 163 },
                NativeAutomation.HotkeyModifiers.Alt => new HashSet<int> { 18, 164, 165 },
                NativeAutomation.HotkeyModifiers.Shift => new HashSet<int> { 16, 160, 161 },
                _ => new HashSet<int> { 91, 92 }
            };
            MacroCleanup.RemoveHotkeyPresses(events, (int)key, modifierKeys);
        }
        catch (Exception ex)
        {
            App.LogError(ex);
        }
    }

    // --- Hotkeys ---

    private bool ApplyHotkeys(bool showError = true)
    {
        if (_windowSource is null) return false;
        try
        {
            var hotkeys = new[] { ParseHotkey(AutoHotkeyBox.Text), ParseHotkey(RecordHotkeyBox.Text), ParseHotkey(StopRecordHotkeyBox.Text), ParseHotkey(PlayHotkeyBox.Text), ParseHotkey(SignalHotkeyBox.Text) };
            if (hotkeys.Select(item => $"{item.Modifiers}:{item.VirtualKey}").Distinct().Count() != hotkeys.Length) throw new InvalidOperationException("Each action needs a different key combination.");
            for (var id = AutoClickHotkeyId; id <= SignalHotkeyId; id++) NativeAutomation.UnregisterHotKey(_windowSource.Handle, id);
            for (var index = 0; index < hotkeys.Length; index++)
            {
                var item = hotkeys[index];
                if (!NativeAutomation.RegisterHotKey(_windowSource.Handle, index + 1, item.Modifiers | NativeAutomation.HotkeyModifiers.NoRepeat, item.VirtualKey))
                    throw new InvalidOperationException("A combination is already used by Windows or another app.");
            }
            SetStatus("HOTKEYS OK");
            SaveSettings();
            return true;
        }
        catch (Exception ex)
        {
            for (var id = AutoClickHotkeyId; id <= SignalHotkeyId; id++) NativeAutomation.UnregisterHotKey(_windowSource.Handle, id);
            if (showError) ShowError(ex.Message);
            return false;
        }
    }

    private void HotkeyBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox box) return;
        e.Handled = true;
        _hotkeyCaptureTarget = box;
        HotkeyCaptureTitle.Text = $"{T("Hotkey for")} {T(HotkeyLabel(box))}";
        HotkeyCaptureHint.Text = T("Press Ctrl, Alt, Shift, or Win together with another key.");
        HotkeyCaptureOverlay.Visibility = Visibility.Visible;
        Keyboard.Focus(HotkeyCaptureOverlay);
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IsCropSessionOpen && e.Key == Key.Escape)
        {
            e.Handled = true;
            _cropDecision?.TrySetResult(false);
            return;
        }
        if (_hotkeyCaptureTarget is null) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { EndHotkeyCapture(); return; }
        if (IsModifierKey(key)) return;
        var modifier = ModifierName(Keyboard.Modifiers);
        if (modifier is null) { HotkeyCaptureHint.Text = T("Include Ctrl, Alt, Shift, or Win before the other key."); return; }
        var original = _hotkeyCaptureTarget.Text;
        _hotkeyCaptureTarget.Text = $"{modifier}+{key}";
        if (!ApplyHotkeys()) { _hotkeyCaptureTarget.Text = original; ApplyHotkeys(false); return; }
        EndHotkeyCapture();
    }

    private void CancelHotkeyCaptureButton_Click(object sender, RoutedEventArgs e) => EndHotkeyCapture();

    private void EndHotkeyCapture()
    {
        _hotkeyCaptureTarget = null;
        HotkeyCaptureOverlay.Visibility = Visibility.Collapsed;
    }

    private static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static string? ModifierName(ModifierKeys modifiers) => modifiers switch
    {
        ModifierKeys.Control => "Ctrl",
        ModifierKeys.Alt => "Alt",
        ModifierKeys.Shift => "Shift",
        ModifierKeys.Windows => "Win",
        _ => null
    };

    private static string HotkeyLabel(TextBox box) => box.Name switch
    {
        nameof(AutoHotkeyBox) => "auto click",
        nameof(RecordHotkeyBox) => "start recording",
        nameof(StopRecordHotkeyBox) => "stop recording",
        nameof(SignalHotkeyBox) => "capture signal",
        _ => "play or stop"
    };

    private static (NativeAutomation.HotkeyModifiers Modifiers, uint VirtualKey) ParseHotkey(string source)
    {
        var parts = source.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) throw new InvalidOperationException("Each hotkey must have exactly two keys, for example Ctrl+F6.");
        var modifier = parts[0].ToLowerInvariant() switch
        {
            "ctrl" or "control" => NativeAutomation.HotkeyModifiers.Control,
            "alt" => NativeAutomation.HotkeyModifiers.Alt,
            "shift" => NativeAutomation.HotkeyModifiers.Shift,
            "win" or "windows" => NativeAutomation.HotkeyModifiers.Win,
            _ => throw new InvalidOperationException("The first key must be Ctrl, Alt, Shift, or Win.")
        };
        if (!Enum.TryParse<Key>(parts[1], true, out var key) || key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
            throw new InvalidOperationException($"The key '{parts[1]}' is not valid.");
        return (modifier, unchecked((uint)KeyInterop.VirtualKeyFromKey(key)));
    }

    // --- Settings ---

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var settings = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(SettingsPath));
            if (settings is null) return;
            _isLoadingSettings = true;
            AutoHotkeyBox.Text = settings.AutoHotkey;
            RecordHotkeyBox.Text = settings.RecordHotkey;
            StopRecordHotkeyBox.Text = settings.StopRecordHotkey;
            PlayHotkeyBox.Text = settings.PlayHotkey;
            SignalHotkeyBox.Text = string.IsNullOrWhiteSpace(settings.SignalHotkey) ? "Ctrl+F10" : settings.SignalHotkey;
            DetectionSwitch.IsChecked = settings.DetectionEnabled;
            IntervalValueBox.Text = settings.Interval;
            IntervalUnitBox.SelectedIndex = Math.Clamp(settings.IntervalUnit, 0, 3);
            SignalWaitBox.Text = int.TryParse(settings.SignalWaitValue, out var wait) ? Math.Clamp(wait, 1, MaxSignalWaitValue).ToString(CultureInfo.InvariantCulture) : "30";
            SignalWaitUnitBox.SelectedIndex = Math.Clamp(settings.SignalWaitUnit, 0, 2);
            ClickButtonBox.SelectedIndex = Math.Clamp(settings.AutoClickButton, 0, 1);
            RepeatBox.Text = settings.Repetitions;
            InfiniteCheck.IsChecked = settings.Infinite;
            if (PlayRepeatBox is not null) PlayRepeatBox.Text = string.IsNullOrEmpty(settings.PlayRepetitions) ? "1" : settings.PlayRepetitions;
            if (PlayInfiniteCheck is not null)
            {
                PlayInfiniteCheck.IsChecked = settings.PlayLoop;
                if (PlayRepeatBox is not null) PlayRepeatBox.IsEnabled = !settings.PlayLoop;
            }
            ThemeBox.SelectedIndex = Math.Clamp(settings.ThemeIndex, 0, ThemePalettes.Length - 1);
            LanguageBox.SelectedIndex = Math.Clamp(settings.LanguageIndex, 0, 1);
            if (CountdownBox is not null) CountdownBox.SelectedIndex = Math.Clamp(settings.CountdownSeconds, 1, 10) - 1;
            _compactMode = settings.CompactMode;
            _recordingFolder = settings.RecordingFolder;
            if (!string.IsNullOrEmpty(_recordingFolder)) RecordingFolderBox.Text = _recordingFolder;
            Topmost = true;
            _isLoadingSettings = false;
        }
        catch (Exception ex)
        {
            // Damaged settings: the app starts with defaults, and the cause is recorded.
            App.LogError(ex);
            _isLoadingSettings = false;
        }
    }

    private void SaveSettings()
    {
        try
        {
            var settings = new UserSettings
            {
                AutoHotkey = AutoHotkeyBox.Text,
                RecordHotkey = RecordHotkeyBox.Text,
                StopRecordHotkey = StopRecordHotkeyBox.Text,
                PlayHotkey = PlayHotkeyBox.Text,
                SignalHotkey = SignalHotkeyBox.Text,
                DetectionEnabled = DetectionSwitch.IsChecked == true,
                Interval = IntervalValueBox.Text,
                IntervalUnit = IntervalUnitBox.SelectedIndex,
                SignalWaitValue = SignalWaitBox.Text,
                SignalWaitUnit = Math.Max(0, SignalWaitUnitBox.SelectedIndex),
                AutoClickButton = ClickButtonBox.SelectedIndex,
                Repetitions = RepeatBox.Text,
                Infinite = InfiniteCheck.IsChecked.GetValueOrDefault(),
                PlayRepetitions = PlayRepeatBox?.Text ?? "1",
                PlayLoop = PlayInfiniteCheck?.IsChecked == true,
                AlwaysOnTop = true,
                ThemeIndex = Math.Max(0, ThemeBox.SelectedIndex),
                LanguageIndex = Math.Max(0, LanguageBox.SelectedIndex),
                CountdownSeconds = GetCountdownSeconds(),
                CompactMode = _compactMode,
                RecordingFolder = _recordingFolder ?? ""
            };
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, _jsonOptions));
        }
        catch (Exception ex)
        {
            // Settings are saved very often; a failure is logged instead of interrupting the user.
            App.LogError(ex);
        }
    }

    private void SetStatus(string text)
    {
        var translated = T(text);
        StatusText.Text = translated;
        if (CompactStatusText is not null) CompactStatusText.Text = translated;
    }

    private void ShowError(string message, double seconds = 4.5)
    {
        var translated = T(message);
        if (_compactMode)
        {
            SetStatus(translated);
            _notificationTimer?.Stop();
            _notificationTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            _notificationTimer.Tick += (_, _) =>
            {
                _notificationTimer.Stop();
                SetStatus("READY");
            };
            _notificationTimer.Start();
            return;
        }

        _pendingConfirmAction = null;
        if (NotificationConfirmButton is not null) NotificationConfirmButton.Visibility = Visibility.Collapsed;
        if (NotificationMessage is not null) NotificationMessage.Text = translated;
        if (NotificationBanner is not null) NotificationBanner.Visibility = Visibility.Visible;

        _notificationTimer?.Stop();
        _notificationTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer.Stop();
            if (NotificationBanner is not null) NotificationBanner.Visibility = Visibility.Collapsed;
        };
        _notificationTimer.Start();
    }

    private void ShowConfirmation(string message, Action onConfirm, string confirmText = "Delete")
    {
        var translated = T(message);
        _pendingConfirmAction = onConfirm;
        if (NotificationConfirmButton is not null)
        {
            NotificationConfirmButton.Content = T(confirmText);
            NotificationConfirmButton.Visibility = Visibility.Visible;
        }
        if (NotificationMessage is not null) NotificationMessage.Text = translated;
        if (NotificationBanner is not null) NotificationBanner.Visibility = Visibility.Visible;

        _notificationTimer?.Stop();
        _notificationTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer.Stop();
            _pendingConfirmAction = null;
            if (NotificationBanner is not null) NotificationBanner.Visibility = Visibility.Collapsed;
        };
        _notificationTimer.Start();
    }

    private void NotificationConfirm_Click(object sender, RoutedEventArgs e)
    {
        _notificationTimer?.Stop();
        if (NotificationBanner is not null) NotificationBanner.Visibility = Visibility.Collapsed;
        var action = _pendingConfirmAction;
        _pendingConfirmAction = null;
        action?.Invoke();
    }

    private void CloseNotification_Click(object sender, RoutedEventArgs e)
    {
        _notificationTimer?.Stop();
        _pendingConfirmAction = null;
        if (NotificationBanner is not null) NotificationBanner.Visibility = Visibility.Collapsed;
    }
}
