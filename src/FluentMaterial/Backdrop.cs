using System;

namespace FluentMaterial;

/// <summary>
/// 自定义区域系统背景元素的托管句柄。区域坐标为父窗口客户区坐标。
/// </summary>
public sealed class Backdrop : IDisposable
{
    private BackdropItem? _item;

    private Backdrop(BackdropItem item) => _item = item;

    public bool IsAlive => _item != null && !_item.IsDead;

    /// <summary>
    /// 在指定窗口的客户区内创建区域背景元素。
    /// 返回 null 表示目标窗口无效或材质笔刷不可用。
    /// </summary>
    public static Backdrop? Create(
        IntPtr hwnd, BackdropMaterial material,
        int x, int y, int width, int height,
        float cornerRadius = 0f, float opacity = 1f)
    {
        var item = BackdropManager.Create(hwnd, material, x, y, width, height, cornerRadius, opacity);
        return item == null ? null : new Backdrop(item);
    }

    /// <summary>更新区域矩形（客户区坐标，即时生效）。</summary>
    public void SetBounds(int x, int y, int width, int height)
    {
        _item?.SetBounds(x, y, width, height);
    }

    /// <summary>更新圆角半径，上限为区域宽高中较小值的一半（即时生效）。</summary>
    public void SetCornerRadius(float radius)
    {
        _item?.SetCornerRadius(radius);
    }

    /// <summary>更新不透明度，取值 0..1（即时生效）。</summary>
    public void SetOpacity(float opacity)
    {
        _item?.SetOpacity(opacity);
    }

    /// <summary>切换材质；目标材质笔刷不可用时保持现有材质。</summary>
    public void SetMaterial(BackdropMaterial material)
    {
        _item?.SetMaterial(material);
    }

    /// <summary>显示或隐藏该背景元素（不影响父窗口）。</summary>
    public void SetVisible(bool visible)
    {
        _item?.SetVisible(visible);
    }

    public void Dispose()
    {
        _item?.Destroy();
        _item = null;
        GC.SuppressFinalize(this);
    }
}
