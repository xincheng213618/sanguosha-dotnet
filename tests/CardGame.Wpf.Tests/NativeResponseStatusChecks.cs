using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CardGame.Core;
using CardGame.Wpf;
using CardGame.Wpf.Controls;
using CardGame.Wpf.Presentation;
using CardGame.Wpf.ViewModels;
using static Program;

internal static class NativeResponseStatusChecks
{
    internal sealed class NativeHost : IDisposable
    {
        public MainViewModel Model { get; }
        public MainWindow Window { get; }
        public FrameworkElement Root { get; }
        private readonly nint _handle;
        private const int ExtendedStyle = -20;
        private const int NoActivate = 0x08000000;
        public NativeHost(MainViewModel model)
        {
            Model = model; model.IsSoundEnabled = false; model.IsMusicEnabled = false;
            Window = new MainWindow(model)
            {
                ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -30000, Top = -30000, Width = 1120, Height = 820
            };
            Root = (FrameworkElement)Window.Content;
            _handle = new WindowInteropHelper(Window).EnsureHandle();
            // ShowActivated alone does not prevent later native activation.
            // Match the existing keyboard fixtures on this owned HWND before
            // loading its real WPF tree; logical focus remains testable.
            SetWindowLong(_handle, ExtendedStyle, GetWindowLong(_handle, ExtendedStyle) | NoActivate);
            Assert((GetWindowLong(_handle, ExtendedStyle) & NoActivate) != 0,
                "The shared hidden native fixture could not disable activation on its owned HWND.");
            var previousParent = SetParent(_handle, new nint(-3));
            Assert(previousParent != 0 || Marshal.GetLastPInvokeError() == 0,
                "The native response fixture could not attach its owned message-only HWND.");
            Window.Show(); ShowWindow(_handle, 0);
            Window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Assert(Window.IsLoaded && Window.IsVisible && !IsWindowVisible(_handle) && GetForegroundWindow() != _handle &&
                (GetWindowLong(_handle, ExtendedStyle) & NoActivate) != 0,
                $"The actual WPF response fixture must remain loaded without becoming a visible or foreground desktop window: " +
                $"loaded={Window.IsLoaded}, WPF visible={Window.IsVisible}, native visible={IsWindowVisible(_handle)}, " +
                $"owns foreground={GetForegroundWindow() == _handle}, no activate={(GetWindowLong(_handle, ExtendedStyle) & NoActivate) != 0}.");
        }
        public void Capture(string output, string label, int width)
        {
            var height = width == 1120 ? 740 : 1080;
            Root.Width = width; Root.Height = height;
            Window.SizeToContent = SizeToContent.WidthAndHeight;
            Window.UpdateLayout();
            Render(Root, width, height, Path.Combine(output, label + $"-{width}.png"));
            Assert(Window.IsLoaded && Window.IsVisible && Root.IsVisible && !IsWindowVisible(_handle) && GetForegroundWindow() != _handle &&
                (GetWindowLong(_handle, ExtendedStyle) & NoActivate) != 0,
                "Rendering native response status activated or exposed the owned test window.");
        }
        public void Dispose() { Window.Content = null; Window.DataContext = null; Window.Close(); }
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetParent(nint child, nint parent);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint handle, int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint handle, int index, int value);
}
