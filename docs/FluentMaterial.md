# FluentMaterial

FluentMaterial 是面向 Windows 的动态库，在指定窗口客户区内创建自定义区域的系统背景材质，材质类型为 Mica 与 Acrylic。区域的位置、尺寸、圆角半径、不透明度、可见性与材质类型均可在创建后随时更新，更新在下一合成帧生效。库通过 C 导出接口供 JNA 等外部绑定调用，同时提供 C# API。

## 运行环境

| 条件 | 要求 |
| --- | --- |
| 操作系统 | Windows 11 22000 (21H2) 及以上（运行时要求，系统API限制） |
| 进程架构 | x64 |
| 宿主运行时 | .NET 10 Desktop Runtime（框架依赖发布） |
| 目标窗口 | 与加载库的进程处于同一桌面，完整性级别满足 UIPI 对 `SetParent` 的要求 |

目标窗口无需修改窗口过程，也无需设置任何整窗 DWM 背景属性。库在目标窗口内部挂载自建的宿主子窗口，材质只存在于自定义区域。

## 分发包内容

`dist\win-x64` 目录包含下列文件，分发时全部文件复制到 JVM 的库搜索路径（`java.library.path`）：

| 文件 | 作用 |
| --- | --- |
| `FluentMaterialNE.dll` | 原生导出 shim，外部绑定的加载入口 |
| `FluentMaterial.dll` | 托管主程序集 |
| `FluentMaterial.runtimeconfig.json` | 托管运行时配置 |
| `FluentMaterial.deps.json` | 依赖清单 |
| `Microsoft.Windows.SDK.NET.dll`、`WinRT.Runtime.dll` | WinRT 投影运行时 |

`FluentMaterialNE.dll` 加载时启动 .NET 运行时并转发导出调用，加载方进程不得已初始化 .NET 运行时；JVM、Python 等非 .NET 进程均可直接加载。

## 材质类型

| 值 | 常量 | 笔刷 |
| --- | --- | --- |
| 0 | Mica | `Compositor.TryCreateBlurredWallpaperBackdropBrush()`，模糊采样桌面壁纸 |
| 1 | Acrylic | `Compositor.CreateHostBackdropBrush()`，DWM 模糊采样目标窗口背后的屏幕内容，`DWMWA_USE_HOSTBACKDROPBRUSH` 设置在目标窗口上，引用计数管理，最后一个 Acrylic 区域销毁时关闭 |

Acrylic 与 Mica 的采样对象均为窗口背后的内容：Acrylic 采样屏幕内容，Mica 采样桌面壁纸，目标窗口自身绘制的内容不参与采样。

目标窗口为 `WS_EX_LAYERED` 顶层窗口或笔刷创建失败时，材质按 Mica → Acrylic → 模糊壁纸的顺序回退，创建调用仍返回有效句柄。

## 挂载与渲染结构

库在专用后台 STA 线程上创建 `DispatcherQueue` 与 `Compositor`，该线程持有消息泵并串行执行全部材质操作。

每个材质区域对应一个自建宿主子窗口，窗口类为 `FluentMaterial.BackdropHost`，样式为 `WS_CHILD`，扩展样式为 `WS_EX_NOREDIRECTIONBITMAP | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`。子窗口通过 `SetParent` 挂到目标窗口，铺满目标窗口客户区，命中测试返回 `HTTRANSPARENT`，鼠标与键盘事件穿透到目标窗口。

子窗口上通过 `ICompositorDesktopInterop.CreateDesktopWindowTarget` 创建下层槽位合成目标，根为铺满的 `ContainerVisual`，材质笔刷挂在 `SpriteVisual` 上：

- 区域：`SpriteVisual.Offset` 与 `SpriteVisual.Size`
- 圆角：`CompositionRoundedRectangleGeometry.CornerRadius` 挂载为 `GeometricClip`
- 不透明度：`SpriteVisual.Opacity`
- 可见性：`SpriteVisual.IsVisible`

目标窗口客户区尺寸变化由 `EVENT_OBJECT_LOCATIONCHANGE` WinEvent 跟踪，宿主子窗口随之调整；目标窗口销毁时子窗口随 `WM_NCDESTROY` 释放，句柄失效。

## 区域坐标

`x`、`y`、`width`、`height` 为目标窗口客户区坐标，单位为物理像素。同一目标窗口可创建多个材质区域，各区域独立。

圆角半径取值范围为 `0` 至 `min(width, height) / 2`，超出部分截断到边界。不透明度取值范围为 `0` 至 `1`，超出部分截断到边界。

## 更新时机

区域、圆角、不透明度、材质、可见性的修改经 `DispatcherQueue.TryEnqueue` 提交到组合线程，属性在下一合成帧生效，无窗口级别的往返等待。

## 导出接口

调用约定为 Cdecl，架构为 x64。返回值 `int` 的导出以 `0` 表示成功，`-1` 表示句柄无效，`-2` 表示参数无效，`-3` 表示目标窗口当前不可见。所有导出可从任意线程调用。

| 导出 | C 签名 | 行为 |
| --- | --- | --- |
| `FM_Create` | `void* FM_Create(void* hwndTarget, int material, int x, int y, int width, int height, float cornerRadius, float opacity)` | 创建材质区域，返回句柄，`0` 表示创建失败 |
| `FM_Destroy` | `int FM_Destroy(void* handle)` | 销毁材质区域并释放句柄 |
| `FM_SetBounds` | `int FM_SetBounds(void* handle, int x, int y, int width, int height)` | 更新区域位置与尺寸 |
| `FM_SetCornerRadius` | `int FM_SetCornerRadius(void* handle, float radius)` | 更新圆角半径 |
| `FM_SetOpacity` | `int FM_SetOpacity(void* handle, float opacity)` | 更新不透明度 |
| `FM_SetMaterial` | `int FM_SetMaterial(void* handle, int material)` | 切换材质类型 |
| `FM_SetVisible` | `int FM_SetVisible(void* handle, int visible)` | 设置可见性，`visible` 非 0 为可见 |
| `FM_GetVersion` | `int FM_GetVersion()` | 返回接口版本，当前为 `1` |

DWM 材质笔刷的创建要求目标窗口处于可见状态。`FM_Create` 在目标窗口不可见时返回 `0`，`FM_SetMaterial` 返回 `-3`，材质切换被拒绝；窗口显示后重新调用即可。

`FM_Create` 的 `hwndTarget` 传入目标窗口 HWND；`material` 取值见材质类型表。句柄在 `FM_Destroy` 之前保持有效，重复销毁返回 `-1`。

## JNA 调用示例

Java 侧以 `Native.load` 加载 `FluentMaterialNE`，接口声明：

```java
import com.sun.jna.Library;
import com.sun.jna.Native;
import com.sun.jna.Pointer;
import com.sun.jna.platform.win32.WinDef.HWND;

public interface FluentMaterial extends Library {
    FluentMaterial INSTANCE = Native.load("FluentMaterialNE", FluentMaterial.class);

    int MATERIAL_MICA = 0;
    int MATERIAL_ACRYLIC = 1;

    Pointer FM_Create(HWND hwndTarget, int material, int x, int y,
                      int width, int height, float cornerRadius, float opacity);
    int FM_Destroy(Pointer handle);
    int FM_SetBounds(Pointer handle, int x, int y, int width, int height);
    int FM_SetCornerRadius(Pointer handle, float radius);
    int FM_SetOpacity(Pointer handle, float opacity);
    int FM_SetMaterial(Pointer handle, int material);
    int FM_SetVisible(Pointer handle, int visible);
    int FM_GetVersion();
}
```

Swing 窗口的 HWND 在窗口显示后通过 `Native.getComponentPointer` 获取，也可用 JNA Platform 的 `User32.INSTANCE.FindWindow` 按窗口类名或标题获取任意窗口：

```java
import javax.swing.*;

public class Demo {
    public static void main(String[] args) throws Exception {
        SwingUtilities.invokeAndWait(() -> {
            JFrame frame = new JFrame("FluentMaterial Demo");
            frame.setSize(800, 600);
            frame.setDefaultCloseOperation(WindowConstants.EXIT_ON_CLOSE);
            frame.setLocationRelativeTo(null);
            frame.setVisible(true);

            HWND hwnd = new HWND(Native.getComponentPointer(frame));
            Pointer handle = FluentMaterial.INSTANCE.FM_Create(
                    hwnd, FluentMaterial.MATERIAL_MICA, 40, 80, 480, 280, 24f, 1f);

            FluentMaterial.INSTANCE.FM_SetBounds(handle, 100, 120, 400, 260);
            FluentMaterial.INSTANCE.FM_SetCornerRadius(handle, 32f);
            FluentMaterial.INSTANCE.FM_SetOpacity(handle, 0.8f);
            FluentMaterial.INSTANCE.FM_SetMaterial(handle, FluentMaterial.MATERIAL_ACRYLIC);
            FluentMaterial.INSTANCE.FM_SetVisible(handle, 0);

            Runtime.getRuntime().addShutdownHook(new Thread(
                    () -> FluentMaterial.INSTANCE.FM_Destroy(handle)));
        });
    }
}
```

依赖为 `net.java.dev.jna:jna:5.x` 与 `net.java.dev.jna:jna-platform:5.x`，JVM 为 x64。

## C# API

托管程序集 `FluentMaterial.dll` 提供面向 C# 调用方的封装：

```csharp
using FluentMaterial;

Backdrop? backdrop = Backdrop.Create(
    hwnd, BackdropMaterial.Mica, x: 40, y: 80, width: 480, height: 280,
    cornerRadius: 24f, opacity: 1f);

backdrop!.SetBounds(100, 120, 400, 260);
backdrop.SetCornerRadius(32f);
backdrop.SetOpacity(0.8f);
backdrop.SetMaterial(BackdropMaterial.Acrylic);
backdrop.SetVisible(false);
backdrop.Dispose();
```

`Backdrop.Create` 目标窗口无效或回退链耗尽时返回 `null`；`IsAlive` 反映句柄有效性。

## 构建

仓库根目录执行：

```
dotnet build FluentMaterial.slnx -c Release
dotnet publish src\FluentMaterial -c Release -r win-x64 --self-contained false -o dist\win-x64
```

发布配置为框架依赖，DNNE 生成原生 shim `FluentMaterialNE.dll`。DNNE 2.1.3 的自包含发布处于实验阶段，运行时报初始化不受支持，发布采用框架依赖配置。

## 示例程序

`samples\CsSample` 为 WinForms 演示，Mica 与 Acrylic 切换按钮、不透明度与圆角滑杆、区域沿 Lissajous 曲线移动的动画，动画由 16 ms 定时器驱动：

```
dotnet run --project samples\CsSample
```

`samples\PythonSample\center_acrylic.py` 为 ctypes 演示，窗口中心显示圆形 Acrylic 区域，随窗口缩放居中更新，`--autoclose 毫秒` 参数用于自动退出：

```
python samples\PythonSample\center_acrylic.py
```
