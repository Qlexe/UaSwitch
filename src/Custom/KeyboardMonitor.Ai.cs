using System.Drawing;
using System.Runtime.InteropServices;

namespace UaSwitch;

internal sealed class AiSelectionGesture
{
    public readonly IntPtr Window;
    public readonly Point Point;
    public readonly int Version;
    public readonly bool Keyboard;
    public AiSelectionGesture(IntPtr window, Point point, int version, bool keyboard)
    { Window = window; Point = point; Version = version; Keyboard = keyboard; }
}

internal sealed class AiOverlayBounds
{
    public readonly Rectangle Bounds;
    public AiOverlayBounds(Rectangle bounds) => Bounds = bounds;
}

/// <summary>Tracks explicit selection gestures, never text. Runs on the existing hook thread.</summary>
internal sealed partial class KeyboardMonitor
{
    public volatile bool AiTrackInput, AiSelectionGestures;
    public volatile AiOverlayBounds? AiOverlay;
    private int _aiVersion;
    public int AiInputVersion => Volatile.Read(ref _aiVersion);
    public event Action<AiSelectionGesture>? AiSelectionRequested;
    private IntPtr _aiDownWindow;
    private Point _aiDownPoint, _aiLastClickPoint;
    private int _aiLastClickTime;
    private IntPtr _aiLastClickWindow;
    private uint _aiSelectionKey;

    private void AiMouse(int message, IntPtr lParam)
    {
        if (!AiTrackInput) { _aiDownWindow = _aiLastClickWindow = IntPtr.Zero; return; }
        var m = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
        if (m.dwExtraInfo == Native.OwnInputMarker) return;
        var point = new Point(m.x, m.y);
        bool overlay = AiOverlay?.Bounds.Contains(point) == true;
        if (message is 0x0201 or 0x0204 or 0x0207 or 0x020A or 0x020B or 0x020E)
        {
            if (!overlay) Interlocked.Increment(ref _aiVersion);
            _aiDownWindow = message == 0x0201 && !overlay && (m.flags & 1) == 0 && AiSelectionGestures
                ? Native.GetForegroundWindow() : IntPtr.Zero;
            _aiDownPoint = point;
            if (message != 0x0201) _aiLastClickWindow = IntPtr.Zero;
        }
        else if (message == 0x0202 && _aiDownWindow != IntPtr.Zero)
        {
            var fg = Native.GetForegroundWindow();
            bool moved = Distance(_aiDownPoint, point) >= 6;
            bool doubleClick = fg == _aiLastClickWindow &&
                unchecked(Environment.TickCount - _aiLastClickTime) <= 500 &&
                Distance(_aiLastClickPoint, point) <= 6;
            if (!overlay && AiSelectionGestures && fg == _aiDownWindow && (m.flags & 1) == 0)
            {
                if (moved || doubleClick)
                {
                    _aiLastClickWindow = IntPtr.Zero;
                    PostAiSelection(fg, point, false);
                }
                else { _aiLastClickWindow = fg; _aiLastClickTime = Environment.TickCount; _aiLastClickPoint = point; }
            }
            _aiDownWindow = IntPtr.Zero;
        }
    }

    private static int Distance(Point a, Point b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void AiKey(Native.KBDLLHOOKSTRUCT k, bool down, bool up)
    {
        if (!AiTrackInput) { _aiSelectionKey = 0; return; }
        if (k.dwExtraInfo == Native.OwnInputMarker) return;
        if (down) Interlocked.Increment(ref _aiVersion);
        if (!AiSelectionGestures || (k.flags & Native.LLKHF_INJECTED) != 0) { _aiSelectionKey = 0; return; }
        if (down && !_alt && !_win && ((_ctrl && k.vkCode == 'A') || (_shift && k.vkCode is >= 0x21 and <= 0x28)))
            _aiSelectionKey = k.vkCode;
        else if (up && _aiSelectionKey != 0 && k.vkCode == _aiSelectionKey)
        {
            _aiSelectionKey = 0;
            PostAiSelection(Native.GetForegroundWindow(), Point.Empty, true);
        }
        else if (down && ModOf(k.vkCode) == Mod.None) _aiSelectionKey = 0;
    }

    private void PostAiSelection(IntPtr fg, Point point, bool keyboard)
    {
        var gesture = new AiSelectionGesture(fg, point, AiInputVersion, keyboard);
        _ui.Post(_ => AiSelectionRequested?.Invoke(gesture), null);
    }
}
