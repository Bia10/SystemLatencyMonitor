using System.Runtime.InteropServices;

namespace SystemLatencyMonitor.App.Services;

internal sealed partial class Win32MessageDialogService : IMessageDialogService
{
    private const string ApplicationName = "SystemLatencyMonitor";

    public void ShowError(string message)
    {
        _ = MessageBox(nint.Zero, message, ApplicationName, Win32MessageBox.OK | Win32MessageBox.IconError);
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint windowHandle, string text, string caption, uint type);
}

internal static class Win32MessageBox
{
    public const uint OK = 0x0000;
    public const uint IconError = 0x0010;
}
