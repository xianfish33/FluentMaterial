using System;
using System.Runtime.InteropServices;
using WinRT;

namespace FluentMaterial.Interop;

internal static class ComInterop
{
    /// <summary>
    /// 把 CsWinRT 投影对象 QueryInterface 到一个 ComImport 互操作接口上。
    /// </summary>
    public static T As<T>(object winrtObject) where T : class
    {
        IntPtr punk = ((IWinRTObject)winrtObject).NativeObject.ThisPtr;
        Guid iid = typeof(T).GUID;
        int hr = Marshal.QueryInterface(punk, in iid, out IntPtr pItf);
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            return (T)Marshal.GetObjectForIUnknown(pItf);
        }
        finally
        {
            Marshal.Release(pItf);
        }
    }
}

/// <summary>
/// ICompositorDesktopInterop（compositor_interop.h），IID 29E691FA-4567-4DCA-B319-D0F207EB6807。
/// 该接口为 IUnknown 派生（非 IInspectable），CreateDesktopWindowTarget 位于 vtable 槽位 3。
/// </summary>
[ComImport]
[Guid("29E691FA-4567-4DCA-B319-D0F207EB6807")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICompositorDesktopInterop
{
    /// <summary>
    /// HRESULT CreateDesktopWindowTarget(HWND hwndTarget, BOOL isTopmost, IDesktopWindowTarget** result)
    /// isTopmost = false 时，目标位于窗口合成树的下层槽位（lower slot）。
    /// 返回原始指针，调用方持有一处引用，用完需 Release。
    /// </summary>
    IntPtr CreateDesktopWindowTarget(IntPtr hwndTarget, [MarshalAs(UnmanagedType.Bool)] bool isTopmost);
}
