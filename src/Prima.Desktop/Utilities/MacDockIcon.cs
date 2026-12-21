using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Prima.Desktop.Utilities;

/// <summary>
/// Sets the macOS Dock and app switcher icon while the app runs. macOS takes these from an .app bundle, so
/// `dotnet run` and the bare executable otherwise show a generic icon; the window icon is not used for them.
/// </summary>
public static class MacDockIcon
{
    private const string ObjCLibrary = "/usr/lib/libobjc.A.dylib";

    /// <summary>
    /// Applies a PNG as the application's icon. Call on the UI thread once the application has started.
    /// </summary>
    /// <returns>True when applied; false on other platforms, inside an .app bundle, or on failure.</returns>
    public static bool TryApply(Stream png)
    {
        if (!OperatingSystem.IsMacOS() ||
            Environment.ProcessPath?.Contains(".app/Contents/MacOS/", StringComparison.Ordinal) == true)
        {
            return false;
        }

        try
        {
            using var buffer = new MemoryStream();
            png.CopyTo(buffer);
            var bytes = buffer.ToArray();

            IntPtr data;
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                data = SendPointerLength(objc_getClass("NSData"), sel_registerName("dataWithBytes:length:"),
                    pinned.AddrOfPinnedObject(), (nuint)bytes.Length);
            }
            finally
            {
                pinned.Free();
            }

            var image = SendPointer(Send(objc_getClass("NSImage"), sel_registerName("alloc")), sel_registerName("initWithData:"), data);
            var application = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            if (image == IntPtr.Zero || application == IntPtr.Zero)
            {
                return false;
            }

            SendPointer(application, sel_registerName("setApplicationIconImage:"), image);
            Send(image, sel_registerName("release"));
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or IOException)
        {
            return false;
        }
    }

    [DllImport(ObjCLibrary)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjCLibrary)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendPointer(IntPtr receiver, IntPtr selector, IntPtr argument);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendPointerLength(IntPtr receiver, IntPtr selector, IntPtr bytes, nuint length);
}
