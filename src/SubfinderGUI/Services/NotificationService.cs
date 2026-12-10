using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace SubfinderGUI.Services;

/// <summary>
/// 扫描结束后的提醒能力。长时间扫描通常在后台进行，用户需要在不切换回来的前提下知道已经跑完。
/// </summary>
public interface INotificationService
{
    /// <summary>扫描结束时提醒用户；窗口已在前台时不做打扰。</summary>
    void NotifyScanFinished();
}

/// <inheritdoc />
public sealed class WindowNotificationService : INotificationService
{
    #region Fields

    private Window? _window;

    #endregion

    #region Construction

    /// <summary>绑定主窗口，只有窗口存在时提醒才有意义。</summary>
    public void Attach(Window window) => _window = window;

    #endregion

    #region Public Methods

    public void NotifyScanFinished()
    {
        if (_window is null || !OperatingSystem.IsWindows())
        {
            return;
        }

        var handle = _window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        // 用户正看着窗口时无需闪烁任务栏。
        if (GetForegroundWindow() == handle)
        {
            return;
        }

        var info = new FlashWindowInfo
        {
            Size = (uint)Marshal.SizeOf<FlashWindowInfo>(),
            Window = handle,
            Flags = FlashTray,
            Count = 3
        };

        FlashWindowEx(ref info);
    }

    #endregion

    #region Interop

    private const uint FlashTray = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashWindowInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashWindowInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    #endregion
}
