# -*- coding: utf-8 -*-
"""FluentMaterial Python 示例：窗口中心显示圆形 Acrylic 材质区域。

用法：
    python center_acrylic.py
    python center_acrylic.py --autoclose 3000   # 3 秒后自动退出（用于验证）
"""
import ctypes
import os
import sys

user32 = ctypes.WinDLL("user32", use_last_error=True)
gdi32 = ctypes.WinDLL("gdi32")
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)

# ---- FluentMaterial 导出（dist\win-x64 下的原生 shim）----
DLL_PATH = os.path.abspath(os.path.join(os.path.dirname(__file__), r"..\..\dist\win-x64\FluentMaterialNE.dll"))
fm = ctypes.CDLL(DLL_PATH)
fm.FM_Create.restype = ctypes.c_void_p
fm.FM_Create.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int, ctypes.c_int,
                         ctypes.c_int, ctypes.c_int, ctypes.c_float, ctypes.c_float]
fm.FM_Destroy.restype = ctypes.c_int
fm.FM_Destroy.argtypes = [ctypes.c_void_p]
fm.FM_SetBounds.restype = ctypes.c_int
fm.FM_SetBounds.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int]
fm.FM_SetCornerRadius.restype = ctypes.c_int
fm.FM_SetCornerRadius.argtypes = [ctypes.c_void_p, ctypes.c_float]

MATERIAL_ACRYLIC = 1
WM_DESTROY = 0x0002
WM_SIZE = 0x0005
WM_TIMER = 0x0113
WS_OVERLAPPEDWINDOW = 0x00CF0000
SW_SHOW = 5
CIRCLE_SIDE_RATIO = 0.6  # 圆形区域边长占客户区短边的比例


class RECT(ctypes.Structure):
    _fields_ = [("left", ctypes.c_long), ("top", ctypes.c_long),
                ("right", ctypes.c_long), ("bottom", ctypes.c_long)]


class WNDCLASSEX(ctypes.Structure):
    _fields_ = [("cbSize", ctypes.c_uint), ("style", ctypes.c_uint),
                ("lpfnWndProc", ctypes.c_void_p), ("cbClsExtra", ctypes.c_int),
                ("cbWndExtra", ctypes.c_int), ("hInstance", ctypes.c_void_p),
                ("hIcon", ctypes.c_void_p), ("hCursor", ctypes.c_void_p),
                ("hbrBackground", ctypes.c_void_p), ("lpszMenuName", ctypes.c_void_p),
                ("lpszClassName", ctypes.c_wchar_p), ("hIconSm", ctypes.c_void_p)]


class MSG(ctypes.Structure):
    _fields_ = [("hwnd", ctypes.c_void_p), ("message", ctypes.c_uint),
                ("wParam", ctypes.c_size_t), ("lParam", ctypes.c_ssize_t),
                ("time", ctypes.c_uint), ("ptX", ctypes.c_long), ("ptY", ctypes.c_long)]


user32.DefWindowProcW.restype = ctypes.c_longlong
user32.DefWindowProcW.argtypes = [ctypes.c_void_p, ctypes.c_uint, ctypes.c_size_t, ctypes.c_ssize_t]
user32.GetMessageW.restype = ctypes.c_int
user32.GetMessageW.argtypes = [ctypes.POINTER(MSG), ctypes.c_void_p, ctypes.c_uint, ctypes.c_uint]
user32.TranslateMessage.argtypes = [ctypes.POINTER(MSG)]
user32.DispatchMessageW.argtypes = [ctypes.POINTER(MSG)]
user32.GetClientRect.restype = ctypes.c_int
user32.GetClientRect.argtypes = [ctypes.c_void_p, ctypes.POINTER(RECT)]
user32.KillTimer.restype = ctypes.c_int
user32.KillTimer.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
user32.SetTimer.restype = ctypes.c_size_t
user32.SetTimer.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint, ctypes.c_void_p]

WNDPROC = ctypes.WINFUNCTYPE(ctypes.c_longlong, ctypes.c_void_p, ctypes.c_uint,
                             ctypes.c_size_t, ctypes.c_ssize_t)

hwnd = ctypes.c_void_p(0)
backdrop = ctypes.c_void_p(0)


def update_circle():
    """把圆形区域放到客户区正中心：正方形 + 圆角半径 = 半边长。"""
    rc = RECT()
    if not user32.GetClientRect(hwnd, ctypes.byref(rc)):
        return
    cw, ch = rc.right - rc.left, rc.bottom - rc.top
    side = int(min(cw, ch) * CIRCLE_SIDE_RATIO)
    if side <= 0:
        return
    x, y = (cw - side) // 2, (ch - side) // 2
    fm.FM_SetBounds(backdrop, x, y, side, side)
    fm.FM_SetCornerRadius(backdrop, side / 2.0)  # 半径 = 半边长，正方形即正圆


@WNDPROC
def wnd_proc(h, msg, wparam, lparam):
    global backdrop
    if msg == WM_SIZE:
        update_circle()
        return 0
    if msg == WM_TIMER:
        user32.KillTimer(hwnd, ctypes.c_void_p(1))
        user32.PostQuitMessage(0)
        return 0
    if msg == WM_DESTROY:
        if backdrop:
            fm.FM_Destroy(backdrop)
            backdrop = ctypes.c_void_p(0)
        user32.PostQuitMessage(0)
        return 0
    return user32.DefWindowProcW(h, msg, wparam, lparam)


def main():
    global hwnd, backdrop
    hinstance = ctypes.c_void_p(kernel32.GetModuleHandleW(None))
    hbr_background = ctypes.c_void_p(gdi32.CreateSolidBrush(ctypes.c_uint(0x00202020)))  # 深灰底，衬托模糊采样

    wc = WNDCLASSEX()
    wc.cbSize = ctypes.sizeof(WNDCLASSEX)
    wc.lpfnWndProc = ctypes.cast(wnd_proc, ctypes.c_void_p)
    wc.hInstance = hinstance
    wc.hbrBackground = hbr_background
    wc.lpszClassName = "PyCenterAcrylicWnd"
    if not user32.RegisterClassExW(ctypes.byref(wc)):
        sys.exit("RegisterClassExW failed")

    hwnd = ctypes.c_void_p(user32.CreateWindowExW(
        0, wc.lpszClassName, "FluentMaterial 中心圆形 Acrylic",
        WS_OVERLAPPEDWINDOW, 160, 160, 960, 720,
        None, None, hinstance, None))
    if not hwnd:
        sys.exit("CreateWindowExW failed")

    user32.ShowWindow(hwnd, SW_SHOW)  # 目标窗口须在 FM_Create 前处于可见状态

    backdrop = ctypes.c_void_p(fm.FM_Create(hwnd, MATERIAL_ACRYLIC, 0, 0, 1, 1, 0.0, 1.0))
    if not backdrop:
        sys.exit("FM_Create failed")

    update_circle()

    if "--autoclose" in sys.argv:
        delay_ms = int(sys.argv[sys.argv.index("--autoclose") + 1])
        user32.SetTimer(hwnd, ctypes.c_void_p(1), ctypes.c_uint(delay_ms), None)

    msg = MSG()
    while user32.GetMessageW(ctypes.byref(msg), None, 0, 0) > 0:
        user32.TranslateMessage(ctypes.byref(msg))
        user32.DispatchMessageW(ctypes.byref(msg))


if __name__ == "__main__":
    main()
