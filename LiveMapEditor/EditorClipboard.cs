using System.Runtime.InteropServices;

namespace Celeste.Mod.LiveMapEditor;

internal static class EditorClipboard
{
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_GetClipboardText();
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_free(IntPtr memory);

    public static string? Read()
    {
        IntPtr memory = IntPtr.Zero;
        try
        {
            memory = SDL_GetClipboardText();
            return Marshal.PtrToStringUTF8(memory);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (memory != IntPtr.Zero) SDL_free(memory);
        }
    }
}
