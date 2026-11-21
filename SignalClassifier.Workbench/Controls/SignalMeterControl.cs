using System;
using System.Drawing;
using System.Windows.Forms;

namespace SignalClassifier.Workbench.Controls;

/// <summary>Displays the current audio level as a horizontal meter.</summary>
public class SignalMeterControl : Control
{
    private int _currentLevel;

    public SignalMeterControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Color.FromArgb(35, 41, 51);
        Size = new Size(200, 42);
    }

    public int CurrentLevel
    {
        get => _currentLevel;
        set
        {
            int level = Math.Clamp(value, 0, 100);
            if (_currentLevel == level) return;
            _currentLevel = level;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width <= 0 || Height <= 0) return;

        using var textBrush = new SolidBrush(Color.WhiteSmoke);
        using var trackBrush = new SolidBrush(Color.FromArgb(20, 24, 31));
        using var activeBrush = new SolidBrush(Color.FromArgb(78, 201, 165));
        string text = $"Signal level  {_currentLevel}%";
        e.Graphics.DrawString(text, Font, textBrush, 0, 0);

        int top = Math.Min(Height, Font.Height + 4);
        int height = Math.Max(0, Math.Min(12, Height - top));
        if (height == 0) return;
        e.Graphics.FillRectangle(trackBrush, 0, top, Width, height);
        e.Graphics.FillRectangle(activeBrush, 0, top, Width * _currentLevel / 100, height);
    }
}
