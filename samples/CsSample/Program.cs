using System;
using System.Drawing;
using System.Numerics;
using System.Windows.Forms;
using FluentMaterial;

namespace CsSample;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new DemoForm());
    }
}

internal sealed class DemoForm : Form
{
    private Backdrop? _backdrop;
    private BackdropMaterial _material = BackdropMaterial.Acrylic;
    private bool _animate = true;
    private readonly long _startMs = Environment.TickCount64;

    private const float RegionSize = 300f;

    private readonly Button _btnMica = new() { Text = "Mica", Left = 16, Top = 16, Width = 80 };
    private readonly Button _btnAcrylic = new() { Text = "Acrylic", Left = 104, Top = 16, Width = 80 };
    private readonly Button _btnToggleMove = new() { Text = "停/动", Left = 192, Top = 16, Width = 80 };
    private readonly TrackBar _trackOpacity = new() { Left = 16, Top = 64, Width = 160, Minimum = 0, Maximum = 100, Value = 100 };
    private readonly TrackBar _trackRadius = new() { Left = 192, Top = 64, Width = 160, Minimum = 0, Maximum = 150, Value = 24 };
    private readonly Label _lbl = new()
    {
        Text = "标签/控件处于背景区域之下时会先被模糊采样覆盖",
        Left = 16, Top = 100, AutoSize = true,
        ForeColor = Color.White,
    };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };

    public DemoForm()
    {
        Text = "FluentMaterial 区域背景演示";
        ClientSize = new Size(860, 560);
        BackColor = Color.FromArgb(32, 32, 40);
        Controls.AddRange([_btnMica, _btnAcrylic, _btnToggleMove, _trackOpacity, _trackRadius, _lbl]);

        _btnMica.Click += (_, _) => SwitchMaterial(BackdropMaterial.Mica);
        _btnAcrylic.Click += (_, _) => SwitchMaterial(BackdropMaterial.Acrylic);
        _btnToggleMove.Click += (_, _) => _animate = !_animate;
        _trackOpacity.ValueChanged += (_, _) => _backdrop?.SetOpacity(_trackOpacity.Value / 100f);
        _trackRadius.ValueChanged += (_, _) => _backdrop?.SetCornerRadius(_trackRadius.Value);
        _timer.Tick += (_, _) => OnFrame();

        Shown += (_, _) =>
        {
            _backdrop = Backdrop.Create(Handle, _material, 280, 180, 300, 300, 24, 1f);
            _timer.Start();
        };

        FormClosed += (_, _) => _backdrop?.Dispose();
    }

    private void SwitchMaterial(BackdropMaterial material)
    {
        _material = material;
        if (_backdrop is { IsAlive: true })
        {
            _backdrop.SetMaterial(material);
            return;
        }
        _backdrop?.Dispose();
        _backdrop = Backdrop.Create(Handle, material, 280, 180, 300, 300, 24, 1f);
    }

    private void OnFrame()
    {
        if (!_animate || _backdrop is not { IsAlive: true }) return;

        float w = ClientSize.Width, h = ClientSize.Height;
        float t = (float)((Environment.TickCount64 - _startMs) / 1000.0);

        float marginX = Math.Max(0f, w - RegionSize - 40f) / 2f;
        float marginY = Math.Max(0f, h - RegionSize - 40f) / 2f;
        float cx = w / 2 + marginX * MathF.Sin(t * 0.7f);
        float cy = h / 2 + marginY * MathF.Sin(t * 1.1f + 1.3f);

        _backdrop.SetBounds((int)(cx - RegionSize / 2), (int)(cy - RegionSize / 2), (int)RegionSize, (int)RegionSize);
    }
}
