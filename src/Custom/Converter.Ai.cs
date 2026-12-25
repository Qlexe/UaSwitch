using System.Runtime.InteropServices;

namespace UaSwitch;

internal sealed class AiSelection
{
    internal readonly IntPtr Window, Focus;
    internal readonly string Text;
    internal readonly int Version;
    internal AiSelection(IntPtr window, IntPtr focus, string text, int version)
    { Window = window; Focus = focus; Text = text; Version = version; }
}

internal sealed partial class Converter
{
    private static readonly uint AiOwnPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();

    private static bool AiClipboardFrom(IntPtr window, IntPtr focus)
    {
        var owner = GetClipboardOwner();
        if (owner == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(owner, out uint ownerPid);
        Native.GetWindowThreadProcessId(window, out uint windowPid);
        Native.GetWindowThreadProcessId(focus, out uint focusPid);
        return ownerPid != 0 && (ownerPid == windowPid || ownerPid == focusPid);
    }

    internal bool AiWindowAllowed(IntPtr fg)
    {
        if (fg == IntPtr.Zero || !_settings.Enabled || IsExcludedApp(fg, out _)) return false;
        Native.GetWindowThreadProcessId(fg, out uint pid);
        return pid != 0 && pid != AiOwnPid;
    }

    internal bool AiContextValid(IntPtr window, IntPtr focus, int version) =>
        _monitor.HooksActive && Native.GetForegroundWindow() == window &&
        Native.FocusWindow(window) == focus && _monitor.AiInputVersion == version &&
        AiWindowAllowed(window);

    private static bool AiModifiersReleased() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }
        .All(v => (Native.GetAsyncKeyState(v) & 0x8000) == 0);

    private static async Task<bool> WaitAiModifiers()
    {
        for (int i = 0; i < 100; i++)
        {
            if (AiModifiersReleased()) return true;
            await Task.Delay(15);
        }
        return false;
    }

    // The copy is requested only after an explicit rewrite action. No text is read by the selection hooks.
    internal async Task<AiSelection?> CaptureAiSelection(IntPtr window, IntPtr focus, int version)
    {
        if (_busy) return null;
        _busy = true;
        try
        {
            if (!await WaitAiModifiers() || !AiContextValid(window, focus, version)) return null;
            if (PasswordGuard.IsPasswordField(window)) throw new AiRewriteException("ШІ заблоковано в полі пароля.");
            var text = await ReadAiSelection(window, focus, version);
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (text!.Length > AiRewriteOptions.MaxSourceLength) throw new AiRewriteException("Виділіть не більше 16 000 символів.");
            // Editors may copy the whole current line instead of an actual selection.
            if (text.EndsWith("\n") && text.TrimEnd('\r', '\n').IndexOf('\n') < 0) return null;
            if (!text.Any(char.IsWhiteSpace) && PasswordGuard.LooksLikeSecret(text))
                throw new AiRewriteException("Текст схожий на пароль або код. Він не надісланий.");
            return new AiSelection(window, focus, text, version);
        }
        finally { _busy = false; }
    }

    private async Task<string?> ReadAiSelection(IntPtr window, IntPtr focus, int version)
    {
        if (!AiContextValid(window, focus, version) || !AiModifiersReleased()) return null;
        var backup = ClipboardBackup.Save();
        uint seq = Native.GetClipboardSequenceNumber();
        if (!AiContextValid(window, focus, version) || !AiModifiersReleased()) return null;
        SendChord(VK_CONTROL, VK_C, Array.Empty<ushort>());
        if (!await WaitClipboardChange(seq, 700)) return null;
        uint owned = Native.GetClipboardSequenceNumber();
        // A background application's clipboard update must never be treated as selected text.
        if (!AiClipboardFrom(window, focus)) return null;
        try
        {
            if (!AiContextValid(window, focus, version)) return null;
            var text = TryGetText();
            return Native.GetClipboardSequenceNumber() == owned && AiClipboardFrom(window, focus) ? text : null;
        }
        finally
        {
            // Do not overwrite a later clipboard update made by the user or another application.
            if (_monitor.AiInputVersion == version && Native.GetClipboardSequenceNumber() == owned) backup.Restore();
        }
    }

    internal async Task<bool> ReplaceAiSelection(AiSelection selection, string result)
    {
        if (_busy || string.IsNullOrWhiteSpace(result)) return false;
        _busy = true;
        try
        {
            if (!await WaitAiModifiers() || !AiContextValid(selection.Window, selection.Focus, selection.Version)) return false;
            if (PasswordGuard.IsPasswordField(selection.Window)) return false;
            var current = await ReadAiSelection(selection.Window, selection.Focus, selection.Version);
            if (current != selection.Text || !AiContextValid(selection.Window, selection.Focus, selection.Version) || !AiModifiersReleased()) return false;
            var backup = ClipboardBackup.Save();
            uint seq = Native.GetClipboardSequenceNumber();
            TrySetText(result);
            if (!await WaitClipboardChange(seq, 300)) return false;
            uint owned = Native.GetClipboardSequenceNumber();
            if (TryGetText() != result || Native.GetClipboardSequenceNumber() != owned) return false;
            try
            {
                if (!AiContextValid(selection.Window, selection.Focus, selection.Version) || !AiModifiersReleased()) return false;
                if (Native.GetClipboardSequenceNumber() != owned) return false;
                if (!AiContextValid(selection.Window, selection.Focus, selection.Version)) return false;
                SendChord(VK_CONTROL, VK_V, Array.Empty<ushort>());
                await Task.Delay(250);
                _monitor.ResetWord();
                return true;
            }
            finally
            {
                if (_monitor.AiInputVersion == selection.Version && Native.GetClipboardSequenceNumber() == owned) backup.Restore();
            }
        }
        finally { _busy = false; }
    }
}
