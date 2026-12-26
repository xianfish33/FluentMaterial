namespace FluentMaterial;

/// <summary>系统背景材质类型。</summary>
public enum BackdropMaterial
{
    /// <summary>Mica：模糊壁纸采样（无窗口属性依赖）。</summary>
    Mica = 0,

    /// <summary>Acrylic：host backdrop 模糊采样，需要 DWMWA_USE_HOSTBACKDROPBRUSH（设置在库的宿主窗口上）。</summary>
    Acrylic = 1,
}
