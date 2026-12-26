using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

using FluentMaterial.Interop;

namespace FluentMaterial;

/// <summary>Backdrop 条目的进程内注册表：导出层的整型句柄在此解析。</summary>
internal static class BackdropManager
{
    private static readonly ConcurrentDictionary<long, BackdropItem> _items = new();
    private static readonly ConcurrentDictionary<IntPtr, BackdropItem> _itemsByParent = new();
    private static long _nextId;

    public static CompositionHostThread Host => CompositionHostThread.Instance;

    public static long AllocateId() => Interlocked.Increment(ref _nextId);

    /// <summary>在合成线程上同步创建条目；失败返回 null。</summary>
    public static BackdropItem? Create(
        IntPtr parentHwnd, BackdropMaterial material,
        int x, int y, int width, int height, float cornerRadius, float opacity)
    {
        if (parentHwnd == IntPtr.Zero) return null;
        // 母窗口不可见时 DWM 材质笔刷创建会阻塞，不可见状态下直接拒绝创建。
        if (!Win32.IsWindowVisible(parentHwnd)) return null;
        var item = Host.RunSync(() => BackdropItem.CreateOnCompositionThread(
            parentHwnd, material, x, y, width, height, cornerRadius, opacity));
        return item;
    }

    public static BackdropItem? Get(long id) =>
        id > 0 && _items.TryGetValue(id, out var item) && !item.IsDead ? item : null;

    public static BackdropItem? FindByParent(IntPtr parentHwnd) =>
        parentHwnd != IntPtr.Zero && _itemsByParent.TryGetValue(parentHwnd, out var item) && !item.IsDead ? item : null;

    public static void Register(BackdropItem item)
    {
        _items[item.Id] = item;
        _itemsByParent[item.ParentHwnd] = item;
    }

    public static void Unregister(long id)
    {
        if (_items.TryRemove(id, out var item))
            _itemsByParent.TryRemove(item.ParentHwnd, out _);
    }

    /// <summary>宿主子窗口 WM_NCDESTROY 时机调用（合成线程上）。</summary>
    public static void HandleHostDestroyed(IntPtr hostHwnd)
    {
        foreach (var item in _items.Values)
        {
            if (item.HostHwnd == hostHwnd)
            {
                item.MarkDeadFromHostDestroy();
                return;
            }
        }
    }

    // ---- 目标窗口 DWMWA_USE_HOSTBACKDROPBRUSH 引用计数（Acrylic 采样开关）----

    private static readonly ConcurrentDictionary<IntPtr, int> _hostBackdropRefCount = new();

    public static void AcquireHostBackdrop(IntPtr parent) =>
        _hostBackdropRefCount.AddOrUpdate(parent, 1, (_, count) => count + 1);

    /// <summary>释放后返回该目标窗口剩余的引用数，归零时由调用方关闭属性。</summary>
    public static int ReleaseHostBackdrop(IntPtr parent)
    {
        int remaining = _hostBackdropRefCount.AddOrUpdate(parent, 0, (_, count) => Math.Max(0, count - 1));
        if (remaining == 0)
            _hostBackdropRefCount.TryRemove(parent, out _);
        return remaining;
    }
}
