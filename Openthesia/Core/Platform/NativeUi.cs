#if OT_WINDOWS
using Vanara.PInvoke;
#endif

namespace Openthesia.Core.Platform;

public enum MessageBoxIcon
{
    Information,
    Warning,
    Error
}

/// <summary>
/// The handful of native UI calls Openthesia needs, routed to Win32 on Windows and
/// to SDL2 elsewhere. SDL2 is already loaded by Veldrid for windowing, so no extra
/// dependency is pulled in.
/// </summary>
public static class NativeUi
{
    public static void SetProcessDpiAware()
    {
#if OT_WINDOWS
        User32.SetProcessDPIAware();
#endif
    }

    public static void MessageBox(string text, string caption, MessageBoxIcon icon = MessageBoxIcon.Information)
    {
#if OT_WINDOWS
        var flags = icon switch
        {
            MessageBoxIcon.Error => User32.MB_FLAGS.MB_ICONERROR,
            MessageBoxIcon.Warning => User32.MB_FLAGS.MB_ICONWARNING,
            _ => User32.MB_FLAGS.MB_ICONINFORMATION
        };

        User32.MessageBox(IntPtr.Zero, text, caption, flags | User32.MB_FLAGS.MB_TOPMOST);
#elif OT_MACOS
        Sdl2Interop.ShowMessageBox(text, caption, icon);
#endif
    }

    /// <summary>
    /// Scale applied to every font size and to <see cref="Ui.Helpers.ImGuiUtils.FixedSize"/>.
    /// It must match the swapchain scale, and Veldrid sizes the swapchain in points on macOS,
    /// so the backing scale factor of a Retina display must not be folded in here.
    /// </summary>
    public static float GetDpiScale(IntPtr windowHandle)
    {
#if OT_WINDOWS
        return Math.Min(2.0f, User32.GetDpiForWindow(windowHandle) / 96.0f);
#else
        return 1.0f;
#endif
    }
}
