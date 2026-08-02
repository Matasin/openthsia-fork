#if OT_MACOS
using System.Runtime.InteropServices;

namespace Openthesia.Core.Platform;

/// <summary>
/// Direct bindings to the SDL2 library Veldrid already loads for windowing.
/// The library file shipped next to the executable is named libsdl2.dylib, which is the
/// exact name Veldrid.SDL2 probes for, so both bindings share a single loaded image.
/// </summary>
internal static class Sdl2Interop
{
    private const string Lib = "libsdl2.dylib";

    public const uint InitAudio = 0x00000010;

    /// <summary>AUDIO_F32LSB</summary>
    public const ushort AudioFormatFloat32 = 0x8120;

    private const uint MessageBoxError = 0x00000010;
    private const uint MessageBoxWarning = 0x00000020;
    private const uint MessageBoxInformation = 0x00000040;

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioSpec
    {
        public int Freq;
        public ushort Format;
        public byte Channels;
        public byte Silence;
        public ushort Samples;
        public ushort Padding;
        public uint Size;
        public IntPtr Callback;
        public IntPtr UserData;
    }

    [DllImport(Lib, EntryPoint = "SDL_ShowSimpleMessageBox")]
    private static extern int ShowSimpleMessageBox(uint flags,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string title,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string message,
        IntPtr window);

    [DllImport(Lib, EntryPoint = "SDL_InitSubSystem")]
    public static extern int InitSubSystem(uint flags);

    [DllImport(Lib, EntryPoint = "SDL_OpenAudioDevice")]
    public static extern uint OpenAudioDevice(IntPtr device, int isCapture,
        ref AudioSpec desired, out AudioSpec obtained, int allowedChanges);

    [DllImport(Lib, EntryPoint = "SDL_CloseAudioDevice")]
    public static extern void CloseAudioDevice(uint device);

    [DllImport(Lib, EntryPoint = "SDL_PauseAudioDevice")]
    public static extern void PauseAudioDevice(uint device, int pauseOn);

    [DllImport(Lib, EntryPoint = "SDL_QueueAudio")]
    public static extern int QueueAudio(uint device, IntPtr data, uint lenBytes);

    [DllImport(Lib, EntryPoint = "SDL_GetQueuedAudioSize")]
    public static extern uint GetQueuedAudioSize(uint device);

    [DllImport(Lib, EntryPoint = "SDL_ClearQueuedAudio")]
    public static extern void ClearQueuedAudio(uint device);

    [DllImport(Lib, EntryPoint = "SDL_GetError")]
    private static extern IntPtr GetErrorPtr();

    public static string GetError() => Marshal.PtrToStringUTF8(GetErrorPtr()) ?? string.Empty;

    public static void ShowMessageBox(string text, string caption, MessageBoxIcon icon)
    {
        var flags = icon switch
        {
            MessageBoxIcon.Error => MessageBoxError,
            MessageBoxIcon.Warning => MessageBoxWarning,
            _ => MessageBoxInformation
        };

        ShowSimpleMessageBox(flags, caption ?? string.Empty, text ?? string.Empty, IntPtr.Zero);
    }
}
#endif
