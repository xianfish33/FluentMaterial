using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FluentMaterial.Interop;

namespace FluentMaterial;

/// <summary>
/// JNA 使用的平铺导出接口（cdecl；x64 下单一调用约定）。
/// 句柄为非零整型 ID，0 表示无效句柄。
/// 返回码：0 成功，-1 无效句柄，-2 参数无效，-3 目标窗口不可见。
/// </summary>
public static class NativeExports
{
    public const int ErrorInvalidHandle = -1;
    public const int ErrorInvalidArgument = -2;
    public const int ErrorTargetHidden = -3;

    /// <summary>材质编号：0 = Mica，1 = Acrylic。</summary>
    public const int MaterialMica = 0;
    public const int MaterialAcrylic = 1;

    /// <summary>
    /// 在目标窗口客户区内创建区域背景元素。
    /// 区域坐标为客户区坐标；cornerRadius 上限为区域宽高中较小值的一半；opacity 取值 0..1。
    /// 成功返回句柄，目标窗口无效或材质笔刷不可用时返回 0。
    /// </summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_Create", CallConvs = [typeof(CallConvCdecl)])]
    public static IntPtr FM_Create(
        IntPtr hwndTarget, int material,
        int x, int y, int width, int height,
        float cornerRadius, float opacity)
    {
        try
        {
            if (hwndTarget == IntPtr.Zero) return IntPtr.Zero;
            if (material is not (MaterialMica or MaterialAcrylic)) return IntPtr.Zero;
            if (width < 0 || height < 0) return IntPtr.Zero;

            var item = BackdropManager.Create(hwndTarget, (BackdropMaterial)material, x, y, width, height, cornerRadius, opacity);
            return item == null ? IntPtr.Zero : (IntPtr)item.Id;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>销毁背景元素；句柄在销毁后失效。对无效句柄不产生任何效果。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_Destroy", CallConvs = [typeof(CallConvCdecl)])]
    public static void FM_Destroy(IntPtr handle)
    {
        try
        {
            if (BackdropManager.Get((long)handle) is { } item)
                item.Destroy();
        }
        catch { /* 销毁失败静默处理 */ }
    }

    /// <summary>更新区域矩形（客户区坐标，即时生效）。返回 0 / -1 / -2。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_SetBounds", CallConvs = [typeof(CallConvCdecl)])]
    public static int FM_SetBounds(IntPtr handle, int x, int y, int width, int height)
    {
        try
        {
            if (BackdropManager.Get((long)handle) is not { } item) return ErrorInvalidHandle;
            if (width < 0 || height < 0) return ErrorInvalidArgument;
            item.SetBounds(x, y, width, height);
            return 0;
        }
        catch
        {
            return ErrorInvalidHandle;
        }
    }

    /// <summary>更新圆角半径（即时生效）。返回 0 / -1。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_SetCornerRadius", CallConvs = [typeof(CallConvCdecl)])]
    public static int FM_SetCornerRadius(IntPtr handle, float cornerRadius)
    {
        try
        {
            if (BackdropManager.Get((long)handle) is not { } item) return ErrorInvalidHandle;
            item.SetCornerRadius(cornerRadius);
            return 0;
        }
        catch
        {
            return ErrorInvalidHandle;
        }
    }

    /// <summary>更新不透明度（0..1，即时生效）。返回 0 / -1。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_SetOpacity", CallConvs = [typeof(CallConvCdecl)])]
    public static int FM_SetOpacity(IntPtr handle, float opacity)
    {
        try
        {
            if (BackdropManager.Get((long)handle) is not { } item) return ErrorInvalidHandle;
            item.SetOpacity(opacity);
            return 0;
        }
        catch
        {
            return ErrorInvalidHandle;
        }
    }

    /// <summary>切换材质（0 = Mica，1 = Acrylic）。目标材质不可用时保持现有材质。返回 0 / -1 / -2。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_SetMaterial", CallConvs = [typeof(CallConvCdecl)])]
    public static int FM_SetMaterial(IntPtr handle, int material)
    {
        try
        {
            if (BackdropManager.Get((long)handle) is not { } item) return ErrorInvalidHandle;
            if (material is not (MaterialMica or MaterialAcrylic)) return ErrorInvalidArgument;
            // 母窗口不可见时 DWM 材质笔刷创建会阻塞，不可见状态下直接拒绝。
            if (!Win32.IsWindowVisible(item.ParentHwnd)) return ErrorTargetHidden;
            item.SetMaterial((BackdropMaterial)material);
            return 0;
        }
        catch
        {
            return ErrorInvalidHandle;
        }
    }

    /// <summary>显示（非零）或隐藏（0）背景元素。返回 0 / -1。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_SetVisible", CallConvs = [typeof(CallConvCdecl)])]
    public static int FM_SetVisible(IntPtr handle, int visible)
    {
        try
        {
            if (BackdropManager.Get((long)handle) is not { } item) return ErrorInvalidHandle;
            item.SetVisible(visible != 0);
            return 0;
        }
        catch
        {
            return ErrorInvalidHandle;
        }
    }

    /// <summary>导出接口版本号。</summary>
    [UnmanagedCallersOnly(EntryPoint = "FM_GetVersion", CallConvs = [typeof(CallConvCdecl)])]
    public static int FM_GetVersion() => 1;
}
