using System.Drawing;
using System.Runtime.InteropServices;

namespace UaSwitch;

/// <summary>A small non-activating overlay; source focus stays in the original application.</summary>
internal sealed class AiPopup : Form
{
    internal AiPopup()
    {
        FormBorderStyle = FormBorderStyle.FixedSingle;
        ControlBox = false; Text = "";
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } // NOACTIVATE | TOOLWINDOW
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
}

internal sealed class AiRewriteController : IDisposable
{
    private readonly AiRewriteOptions _options;
    private readonly KeyboardMonitor _monitor;
    private readonly Converter _converter;
    private readonly Func<bool> _allowed;
    private readonly Action<string> _notice;
    private readonly System.Windows.Forms.Timer _timer;
    private AiPopup? _popup;
    private IntPtr _window, _focus;
    private int _version;
    private Point _anchor;
    private CancellationTokenSource? _job;
    private AiSelection? _previewSelection;
    private Button? _replaceButton;
    private bool _disposed, _result, _replacing;

    internal AiRewriteController(AiRewriteOptions options, KeyboardMonitor monitor, Converter converter, Func<bool> allowed, Action<string> notice)
    {
        _options = options; _monitor = monitor; _converter = converter; _allowed = allowed; _notice = notice;
        _monitor.AiSelectionRequested += OnSelection;
        _timer = new System.Windows.Forms.Timer { Interval = 150 };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    internal void Apply()
    {
        _monitor.AiTrackInput = _options.Enabled;
        _monitor.AiSelectionGestures = _options.Enabled && _options.ShowOnSelection;
        if (!_options.Enabled || !_allowed()) { _job?.Cancel(); ClosePopup(); }
    }

    private bool CanUse(IntPtr window) => !_disposed && _options.Enabled && _options.Presets.Count > 0 &&
        _allowed() && _monitor.HooksActive && _converter.AiWindowAllowed(window);

    private async void OnSelection(AiSelectionGesture gesture)
    {
        if (!_options.ShowOnSelection || _job != null || _result || _replacing || _disposed) return;
        // Let the target process finish the mouse/keyboard selection before presenting the button.
        await Task.Delay(70);
        if (!_options.ShowOnSelection || _job != null || _result || _disposed ||
            gesture.Version != _monitor.AiInputVersion || Native.GetForegroundWindow() != gesture.Window || !CanUse(gesture.Window)) return;
        var anchor = gesture.Point;
        if (gesture.Keyboard)
        {
            if (!CaretPoint(gesture.Window, out anchor)) anchor = Cursor.Position;
        }
        else
        {
            var info = new Native.CURSORINFO { cbSize = Marshal.SizeOf<Native.CURSORINFO>() };
            bool textCursor = Native.GetCursorInfo(ref info) && info.hCursor == Native.LoadCursor(IntPtr.Zero, (IntPtr)32513);
            if (!textCursor && !CaretPoint(gesture.Window, out _)) return;
        }
        if (PasswordGuard.IsPasswordField(gesture.Window) || gesture.Version != _monitor.AiInputVersion || Native.GetForegroundWindow() != gesture.Window) return;
        BeginContext(gesture.Window, anchor);
        ShowLauncher();
    }

    internal void InvokeHotkey()
    {
        if (_job != null || _replacing) return;
        var window = Native.GetForegroundWindow();
        if (!CanUse(window) || PasswordGuard.IsPasswordField(window)) { _notice("ШІ недоступний у цьому вікні. Перевірте налаштування."); return; }
        var point = CaretPoint(window, out var caret) ? caret : Cursor.Position;
        BeginContext(window, point);
        ExecuteButton();
    }

    private static bool CaretPoint(IntPtr window, out Point point)
    {
        point = Point.Empty;
        uint tid = Native.GetWindowThreadProcessId(window, out _);
        var info = new Native.GUITHREADINFO { cbSize = Marshal.SizeOf<Native.GUITHREADINFO>() };
        if (!Native.GetGUIThreadInfo(tid, ref info) || info.hwndCaret == IntPtr.Zero || info.rcCaret.Bottom <= info.rcCaret.Top) return false;
        var p = new Native.POINT { X = info.rcCaret.Right, Y = info.rcCaret.Bottom };
        if (!Native.ClientToScreen(info.hwndCaret, ref p)) return false;
        point = new Point(p.X, p.Y); return true;
    }

    private void BeginContext(IntPtr window, Point anchor)
    {
        ClosePopup();
        _window = window; _focus = Native.FocusWindow(window); _version = _monitor.AiInputVersion;
        _anchor = anchor;
    }

    private bool ContextValid() => CanUse(_window) && _converter.AiContextValid(_window, _focus, _version);

    private static Button ActionButton(string title, Action action, int width = 210)
    {
        var button = new Button { Text = title, Width = width, Height = 32, Margin = new Padding(3) };
        button.Click += (_, _) => action();
        return button;
    }

    private void Display(int width, int height, IEnumerable<Control> controls)
    {
        // Dispose only the previous visual; keep the selection context for preview/replace.
        HideVisual();
        var screen = Screen.FromPoint(_anchor).WorkingArea;
        width = Math.Min(width, screen.Width - 8); height = Math.Min(height, screen.Height - 8);
        var popup = new AiPopup { ClientSize = new Size(width, height) };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(3) };
        foreach (var c in controls) panel.Controls.Add(c);
        popup.Controls.Add(panel);
        Theme.Apply(popup);
        popup.Location = new Point(Math.Max(screen.Left, Math.Min(_anchor.X + 8, screen.Right - popup.Width)),
            Math.Max(screen.Top, _anchor.Y + 14 + popup.Height <= screen.Bottom ? _anchor.Y + 14 : Math.Min(_anchor.Y - popup.Height - 8, screen.Bottom - popup.Height)));
        _popup = popup;
        // Register the area before showing it so clicks on the overlay don't change the selection version.
        _monitor.AiOverlay = new AiOverlayBounds(popup.Bounds);
        popup.Show();
        // Account for DPI scaling at creation.
        popup.Location = new Point(Math.Max(screen.Left, Math.Min(popup.Left, screen.Right - popup.Width)),
            Math.Max(screen.Top, Math.Min(popup.Top, screen.Bottom - popup.Height)));
        _monitor.AiOverlay = new AiOverlayBounds(popup.Bounds);
    }

    private void ShowLauncher()
    {
        _result = false;
        Display(112, 44, new[] { ActionButton("✦  ШІ", ExecuteButton, 98) });
    }

    private void ExecuteButton()
    {
        if (!ContextValid()) { ClosePopup(); return; }
        if (_options.Direct) { StartRewrite(_options.Presets[_options.DefaultPresetIndex].Copy()); return; }
        var items = _options.Presets.Select((p, i) => (Control)ActionButton(
            (i == _options.DefaultPresetIndex ? "★ " : "") + p.Name, () => StartRewrite(p.Copy()), 250)).ToList();
        items.Add(ActionButton("Закрити", ClosePopup, 250));
        Display(285, Math.Min(440, 12 + items.Count * 38), items);
    }

    private async void StartRewrite(AiPreset preset)
    {
        if (_job != null || !ContextValid()) { ClosePopup(); return; }
        var config = _options.Copy();
        using var job = new CancellationTokenSource();
        _job = job; _result = false;
        // No activation and no clipboard access until this explicit action.
        Display(233, 85, new Control[]
        {
            new Label { Text = "Gemini перегенеровує…", AutoSize = true, Margin = new Padding(6, 8, 3, 3) },
            ActionButton("Скасувати", () => { job.Cancel(); HideVisual(); })
        });
        try
        {
            string key;
            try { key = AiKeyStore.Read(); }
            catch { throw new AiRewriteException("Не вдалося прочитати ключ. Збережіть його знову у вкладці «ШІ»."); }
            if (string.IsNullOrWhiteSpace(key)) throw new AiRewriteException("Додайте ключ Google API у вкладці «ШІ».");
            var selection = await _converter.CaptureAiSelection(_window, _focus, _version);
            job.Token.ThrowIfCancellationRequested();
            if (selection == null) throw new AiRewriteException("Не вдалося отримати виділений текст. Виділіть його та спробуйте повторно.");
            if (!ContextValid()) throw new AiRewriteException("Виділення змінилося. Спробуйте повторно.");
            var result = await GeminiRewriteClient.RewriteAsync(key, config.Model, preset.Prompt, selection.Text, job.Token);
            job.Token.ThrowIfCancellationRequested();
            if (_disposed || !_options.Enabled || !_allowed()) return;
            if (!config.Preview && ContextValid())
            {
                if (await _converter.ReplaceAiSelection(selection, result))
                { ClosePopup(); return; }
            }
            job.Token.ThrowIfCancellationRequested();
            if (!_disposed && _options.Enabled) ShowResult(selection, result);
        }
        catch (OperationCanceledException) { ClosePopup(); }
        catch (AiRewriteException ex) { ClosePopup(); if (!_disposed) _notice(ex.Message); }
        catch { ClosePopup(); if (!_disposed) _notice("Не вдалося перегенерувати текст. Спробуйте повторно."); }
        finally { if (ReferenceEquals(_job, job)) _job = null; if (!_result) ClosePopup(); }
    }

    private void ShowResult(AiSelection selection, string result)
    {
        _result = true; _previewSelection = selection;
        var text = new TextBox { Multiline = true, ReadOnly = true, Text = result, Width = 350, Height = 180, ScrollBars = ScrollBars.Vertical };
        var message = new Label { Text = "Результат Gemini", AutoSize = true };
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        Button? replace = null;
        replace = ActionButton("Замінити", async () =>
        {
            if (_job != null || _replacing || !ContextValid()) return;
            _replacing = true;
            replaceButtonBusy(true);
            bool success = false;
            try { success = await _converter.ReplaceAiSelection(selection, result); }
            catch { }
            _replacing = false;
            if (success) ClosePopup();
            else { replaceButtonBusy(false); _notice("Виділення змінилося. Можете скопіювати результат."); }
        }, 110);
        void replaceButtonBusy(bool busy) { if (replace != null && !replace.IsDisposed) replace.Enabled = !busy && ContextValid(); }
        _replaceButton = replace;
        buttons.Controls.Add(replace);
        buttons.Controls.Add(ActionButton("Копіювати", () =>
        {
            if (_replacing) return;
            try { Clipboard.SetText(result); ClosePopup(); }
            catch { _notice("Не вдалося скопіювати результат."); }
        }, 110));
        buttons.Controls.Add(ActionButton("Закрити", () => { if (!_replacing) ClosePopup(); }, 95));
        Display(372, 270, new Control[] { message, text, buttons });
        _replaceButton = replace;
        replaceButtonBusy(false);
    }

    private void Tick()
    {
        if (_popup == null) return;
        if (!_options.Enabled || !_allowed()) { _job?.Cancel(); ClosePopup(); return; }
        if (_result)
        {
            if (_replaceButton != null) _replaceButton.Enabled = _job == null && !_replacing && _previewSelection != null && ContextValid();
            return;
        }
        if (_job == null && !ContextValid()) ClosePopup();
    }

    private void HideVisual()
    {
        _monitor.AiOverlay = null;
        if (_popup != null) { _popup.Close(); _popup.Dispose(); _popup = null; }
    }

    private void ClosePopup()
    {
        HideVisual(); _result = false; _previewSelection = null; _replaceButton = null;
    }

    public void Dispose()
    {
        _disposed = true; _monitor.AiSelectionRequested -= OnSelection;
        _job?.Cancel(); ClosePopup(); _timer.Stop(); _timer.Dispose();
        _monitor.AiTrackInput = _monitor.AiSelectionGestures = false;
    }
}
