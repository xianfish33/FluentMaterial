using System;
using System.Runtime.InteropServices;
using FluentMaterial.Interop;

namespace FluentMaterial;

/// <summary>
/// 宿主子窗口的窗口过程：输入穿透（HTTRANSPARENT）、背景留空、
/// 父窗口客户区变化跟踪、宿主窗口销毁时的条目清理。
/// </summary>
internal static class BackdropWndProc
{
    private static bool _classRegistered;

    public static readonly Win32.WndProcDelegate Callback = WndProc; // 持有引用，防止委托被 GC 回收

    public static void EnsureHostClassRegistered()
    {
        if (_classRegistered) return;

        var wc = new Win32.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(),
            style = 0,
            lpfnWndProc = Callback,
            hInstance = Win32.GetModuleHandleW(null),
            hbrBackground = IntPtr.Zero, // 背景留空，全部交给 DWM 合成
            lpszClassName = CompositionHostThread.HostWindowClassName,
        };
        if (Win32.RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410 /* ERROR_CLASS_ALREADY_EXISTS */)
            throw new InvalidOperationException("RegisterClassExW failed");
        _classRegistered = true;
    }

    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case Win32.WM_NCHITTEST:
                return (IntPtr)Win32.HTTRANSPARENT; // 鼠标穿透，交给父窗口处理

            case Win32.WM_ERASEBKGND:
                return (IntPtr)1;

            case Win32.WM_PAINT:
                Win32.ValidateRect(hwnd, IntPtr.Zero);
                return IntPtr.Zero;

            case Win32.WM_NCDESTROY:
                BackdropManager.HandleHostDestroyed(hwnd);
                return IntPtr.Zero;
        }
        return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    /// <summary>父窗口客户区变化（移动 / 缩放 / 最小化恢复）：宿主子窗口铺满父窗口客户区。</summary>
    public static void OnParentClientChanged(IntPtr parentHwnd)
    {
        var item = BackdropManager.FindByParent(parentHwnd);
        if (item == null) return;

        if (!Win32.GetClientRect(parentHwnd, out var rc)) return;
        int cx = Math.Max(0, rc.Right - rc.Left);
        int cy = Math.Max(0, rc.Bottom - rc.Top);
        Win32.SetWindowPos(item.HostHwnd, IntPtr.Zero, 0, 0, cx, cy,
            Win32.SWP_NOMOVE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
