using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using FluentMaterial.Interop;

namespace FluentMaterial;

/// <summary>
/// 一个自定义区域系统背景元素：宿主子窗口 + 下层槽位 DesktopWindowTarget +
/// 材质笔刷 Sprite（圆角几何裁剪、不透明度）。区域坐标为父窗口客户区坐标。
/// </summary>
internal sealed class BackdropItem
{
    private readonly Compositor _compositor;
    private CompositionTarget? _target;
    private SpriteVisual? _sprite;
    private CompositionRoundedRectangleGeometry? _geometry;
    private BackdropMaterial _material;
    private bool _ownsHostBackdrop;
    private bool _dead;

    public long Id { get; private set; }
    public IntPtr ParentHwnd { get; }
    public IntPtr HostHwnd { get; private set; }

    private float _radius;

    public bool IsDead => _dead;

    private BackdropItem(long id, IntPtr parentHwnd, Compositor compositor, BackdropMaterial material)
    {
        Id = id;
        ParentHwnd = parentHwnd;
        _compositor = compositor;
        _material = material;
    }

    /// <summary>在合成线程上执行。返回 null 表示材质笔刷不可用或宿主窗口创建失败。</summary>
    public static BackdropItem? CreateOnCompositionThread(
        IntPtr parentHwnd, BackdropMaterial material,
        int x, int y, int width, int height, float cornerRadius, float opacity)
    {
        if (!Win32.GetClientRect(parentHwnd, out var prc))
            return null;

        int clientW = Math.Max(0, prc.Right - prc.Left);
        int clientH = Math.Max(0, prc.Bottom - prc.Top);

        var host = CompositionHostThread.Instance;
        var compositor = host.Compositor;

        // 宿主子窗口铺满父窗口客户区；背景区域与圆角由 Sprite 几何决定，
        // 区域更新只涉及合成属性赋值，无窗口级往返。
        IntPtr hwnd = Win32.CreateWindowExW(
            Win32.WS_EX_NOREDIRECTIONBITMAP | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT,
            CompositionHostThread.HostWindowClassName, string.Empty,
            Win32.WS_CHILD | Win32.WS_VISIBLE,
            0, 0, clientW, clientH,
            parentHwnd, IntPtr.Zero, Win32.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            return null;

        var item = new BackdropItem(BackdropManager.AllocateId(), parentHwnd, compositor, material) { HostHwnd = hwnd };

        ICompositorDesktopInterop interop = ComInterop.As<ICompositorDesktopInterop>(compositor);
        IntPtr pTarget = interop.CreateDesktopWindowTarget(hwnd, false);
        var target = CompositionTarget.FromAbi(pTarget);
        Marshal.Release(pTarget);
        item._target = target;

        var root = compositor.CreateContainerVisual();
        root.RelativeSizeAdjustment = new Vector2(1f, 1f);
        target.Root = root;

        var brush = item.TryCreateBrush(material, out bool isHostBrush);
        if (brush == null)
        {
            item.ReleaseResourcesOnCompositionThread();
            return null;
        }
        // DWMWA_USE_HOSTBACKDROPBRUSH 只对顶层窗口生效，挂在目标窗口上并按条目引用计数。
        if (isHostBrush)
        {
            item._ownsHostBackdrop = true;
            BackdropManager.AcquireHostBackdrop(parentHwnd);
            SetHostBackdropEnabled(parentHwnd, true);
        }

        var sprite = compositor.CreateSpriteVisual();
        sprite.Brush = brush;
        sprite.Size = new Vector2(Math.Max(0, width), Math.Max(0, height));
        sprite.Offset = new Vector3(x, y, 0);
        sprite.Opacity = Clamp01(opacity);
        root.Children.InsertAtTop(sprite);
        item._sprite = sprite;

        var geometry = compositor.CreateRoundedRectangleGeometry();
        geometry.Offset = new Vector2(0f, 0f);
        geometry.Size = sprite.Size;
        item._radius = ClampRadius(cornerRadius, sprite.Size.X, sprite.Size.Y);
        geometry.CornerRadius = new Vector2(item._radius, item._radius);
        var clip = compositor.CreateGeometricClip();
        clip.Geometry = geometry;
        sprite.Clip = clip;
        item._geometry = geometry;

        BackdropManager.Register(item);
        return item;
    }

    // ---- 任意线程调用的公开接口（封送到合成线程）----

    public void SetBounds(int x, int y, int width, int height) =>
        CompositionHostThread.Instance.Post(() => ApplyBounds(x, y, width, height));

    public void SetCornerRadius(float radius) =>
        CompositionHostThread.Instance.Post(() => ApplyCornerRadius(radius));

    public void SetOpacity(float opacity) =>
        CompositionHostThread.Instance.Post(() => ApplyOpacity(opacity));

    public void SetMaterial(BackdropMaterial material)
    {
        // 母窗口不可见时 DWM 材质笔刷创建会阻塞，隐藏状态下拒绝切换。
        CompositionHostThread.Instance.Post(() =>
        {
            if (Win32.IsWindowVisible(ParentHwnd))
                ApplyMaterial(material);
        });
    }

    public void SetVisible(bool visible) =>
        CompositionHostThread.Instance.Post(() => ApplyVisible(visible));

    public void Destroy() =>
        CompositionHostThread.Instance.Post(DestroyOnCompositionThread);

    // ---- 合成线程上执行的实现 ----

    private void ApplyBounds(int x, int y, int width, int height)
    {
        if (_dead || _sprite == null || _geometry == null) return;
        float w = Math.Max(0, width), h = Math.Max(0, height);
        _sprite.Size = new Vector2(w, h);
        _sprite.Offset = new Vector3(x, y, 0);
        _geometry.Size = new Vector2(w, h);
        _radius = ClampRadius(_radius, w, h);
        _geometry.CornerRadius = new Vector2(_radius, _radius);
    }

    private void ApplyCornerRadius(float radius)
    {
        if (_dead || _sprite == null || _geometry == null) return;
        _radius = ClampRadius(radius, _sprite.Size.X, _sprite.Size.Y);
        _geometry.CornerRadius = new Vector2(_radius, _radius);
    }

    private void ApplyOpacity(float opacity)
    {
        if (_dead || _sprite == null) return;
        _sprite.Opacity = Clamp01(opacity);
    }

    private void ApplyMaterial(BackdropMaterial material)
    {
        if (_dead || _sprite == null) return;
        var brush = TryCreateBrush(material, out bool isHostBrush);
        if (brush == null) return; // 目标材质不可用时保持现有材质
        _material = material;
        UpdateHostBackdropOwnership(isHostBrush);
        _sprite.Brush = brush;
    }

    private void UpdateHostBackdropOwnership(bool needHost)
    {
        if (_ownsHostBackdrop == needHost) return;
        if (needHost)
        {
            _ownsHostBackdrop = true;
            BackdropManager.AcquireHostBackdrop(ParentHwnd);
            SetHostBackdropEnabled(ParentHwnd, true);
        }
        else
        {
            _ownsHostBackdrop = false;
            if (BackdropManager.ReleaseHostBackdrop(ParentHwnd) == 0)
                SetHostBackdropEnabled(ParentHwnd, false);
        }
    }

    private void ApplyVisible(bool visible)
    {
        if (_dead || _sprite == null) return;
        _sprite.IsVisible = visible;
    }

    private void DestroyOnCompositionThread()
    {
        if (_dead) return;
        _dead = true;
        BackdropManager.Unregister(Id);
        ReleaseResourcesOnCompositionThread();
    }

    /// <summary>WM_NCDESTROY 时机调用（必然发生在合成线程上）。</summary>
    internal void MarkDeadFromHostDestroy()
    {
        if (_dead) return;
        _dead = true;
        BackdropManager.Unregister(Id);
        ReleaseResourcesOnCompositionThread();
    }

    private void ReleaseResourcesOnCompositionThread()
    {
        if (_ownsHostBackdrop)
        {
            _ownsHostBackdrop = false;
            if (BackdropManager.ReleaseHostBackdrop(ParentHwnd) == 0)
                SetHostBackdropEnabled(ParentHwnd, false);
        }
        try
        {
            if (_target != null)
            {
                _target.Root = null;
                _target = null;
            }
        }
        catch { /* 目标窗口销毁竞态下允许失败 */ }
        _sprite = null;
        _geometry = null;
        if (HostHwnd != IntPtr.Zero)
        {
            Win32.DestroyWindow(HostHwnd);
            HostHwnd = IntPtr.Zero;
        }
    }

    // ---- 材质笔刷 ----

    private CompositionBrush? TryCreateBrush(BackdropMaterial material, out bool isHostBackdrop)
    {
        isHostBackdrop = false;

        if (material == BackdropMaterial.Mica)
        {
            var wallpaper = _compositor.TryCreateBlurredWallpaperBackdropBrush();
            if (wallpaper != null) return wallpaper;
        }

        try
        {
            var host = _compositor.CreateHostBackdropBrush();
            if (host != null)
            {
                isHostBackdrop = true;
                return host;
            }
        }
        catch { /* 系统不支持 host backdrop 时降级 */ }

        return _compositor.TryCreateBlurredWallpaperBackdropBrush();
    }

    private static void SetHostBackdropEnabled(IntPtr hwnd, bool enabled)
    {
        int value = enabled ? 1 : 0;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_USE_HOSTBACKDROPBRUSH, ref value, sizeof(int));
    }

    // ---- 工具 ----

    private static float ClampRadius(float radius, float width, float height) =>
        Math.Clamp(radius, 0f, MathF.Max(0f, MathF.Min(width, height) / 2f));

    private static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);
}
