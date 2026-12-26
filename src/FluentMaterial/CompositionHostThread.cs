using System;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.System;
using Windows.UI.Composition;
using FluentMaterial.Interop;

namespace FluentMaterial;

/// <summary>
/// 专用合成线程：持有 DispatcherQueue、Compositor、宿主窗口类与 WinEvent 侦听，
/// 运行消息泵。全部 Composition 对象与宿主子窗口归属该线程。
/// </summary>
internal sealed class CompositionHostThread
{
    public const string HostWindowClassName = "FluentMaterial.BackdropHost";

    public static CompositionHostThread Instance { get; } = new();

    private readonly object _gate = new();
    private Thread? _thread;
    private readonly ManualResetEventSlim _ready = new(false);

    private DispatcherQueue? _dispatcher;
    private Compositor? _compositor;
    private IntPtr _dqController;
    private Win32.WinEventDelegate? _winEventCallback; // 持有引用，防止委托被 GC 回收
    private Exception? _startupError;

    public int ThreadId { get; private set; }

    public Compositor Compositor => _compositor ?? throw new InvalidOperationException("composition thread not running");

    private bool IsOnCompositionThread => Environment.CurrentManagedThreadId == ThreadId;

    /// <summary>首次调用时启动线程并等待就绪；线程启动失败则抛出启动异常。</summary>
    public void EnsureStarted()
    {
        lock (_gate)
        {
            if (_thread == null)
            {
                _thread = new Thread(ThreadProc)
                {
                    IsBackground = true,
                    Name = "FluentMaterial.Composition",
                };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
        }
        _ready.Wait();
        if (_startupError != null)
            throw new InvalidOperationException("composition thread failed to start", _startupError);
    }

    /// <summary>把动作封送到合成线程执行（队列不可用时静默丢弃，仅发生在合成线程关闭阶段）。</summary>
    public void Post(Action action)
    {
        EnsureStarted();
        if (IsOnCompositionThread)
        {
            action();
            return;
        }
        _dispatcher?.TryEnqueue(() => action());
    }

    /// <summary>在合成线程上同步执行并返回结果（供创建流程取回句柄）。</summary>
    public T RunSync<T>(Func<T> func)
    {
        EnsureStarted();
        if (IsOnCompositionThread)
            return func();

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher?.TryEnqueue(() =>
        {
            try
            {
                tcs.SetResult(func());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task.GetAwaiter().GetResult();
    }

    private void ThreadProc()
    {
        try
        {
            var options = new Win32.DispatcherQueueOptions
            {
                dwSize = (uint)Marshal.SizeOf<Win32.DispatcherQueueOptions>(),
                threadType = Win32.DQTYPE_THREAD_CURRENT,
                apartmentType = Win32.DQTAT_COM_NONE,
            };
            int hr = Win32.CreateDispatcherQueueController(options, out _dqController);
            Marshal.ThrowExceptionForHR(hr);

            _dispatcher = DispatcherQueue.GetForCurrentThread();
            _compositor = new Compositor();

            _winEventCallback = OnWinEvent;
            _ = Win32.SetWinEventHook(
                Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero, _winEventCallback, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);

            BackdropWndProc.EnsureHostClassRegistered();
        }
        catch (Exception ex)
        {
            _startupError = ex;
        }
        finally
        {
            _ready.Set();
        }

        if (_startupError != null) return;

        while (Win32.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessageW(ref msg);
        }

        _compositor = null;
        if (_dqController != IntPtr.Zero)
        {
            Marshal.Release(_dqController);
            _dqController = IntPtr.Zero;
        }
    }

    private static void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (idObject != Win32.OBJID_WINDOW || idChild != Win32.CHILDID_SELF) return;
        BackdropWndProc.OnParentClientChanged(hwnd);
    }
}
