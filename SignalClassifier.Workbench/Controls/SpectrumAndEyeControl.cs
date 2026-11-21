namespace SignalClassifier.Workbench.Controls;

public class SpectrumAndEyeControl : Control
{
    private const int RefreshRateFps = 10;
    private readonly System.Windows.Forms.Timer _updateTimer;
    private float[] _spectrumDb = Array.Empty<float>();
    private float[] _symbolHistogram = Array.Empty<float>();
    private double _estimatedBandwidthHz = 0.0;

    public SpectrumAndEyeControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | 
                 ControlStyles.UserPaint, true);
        DoubleBuffered = true;

        // Explicit small font so labels don't overflow the control bounds
        Font = new Font("Segoe UI", 7.5F);

        _updateTimer = new System.Windows.Forms.Timer { Interval = 1000 / RefreshRateFps };
        _updateTimer.Tick += (s, e) => Invalidate();
        _updateTimer.Start();
    }

    public void UpdateDisplay(float[] spectrumDb, float[] symbolHistogram, double estimatedBandwidthHz)
    {
        _spectrumDb = spectrumDb ?? Array.Empty<float>();
        _symbolHistogram = symbolHistogram ?? Array.Empty<float>();
        _estimatedBandwidthHz = estimatedBandwidthHz;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

        var clientRect = ClientRectangle;
        var leftWidth = (int)(clientRect.Width * 0.68);
        var rightWidth = clientRect.Width - leftWidth;

        // Draw dark navy/charcoal background
        using var bgBrush = new SolidBrush(Color.FromArgb(18, 22, 28));
        g.FillRectangle(bgBrush, clientRect);

        // Draw left panel: Real-Time Baseband FFT Spectrum
        DrawSpectrum(g, clientRect.X, clientRect.Y, leftWidth, clientRect.Height);

        // Draw right panel: 4-FSK Symbol Level Histogram
        DrawHistogram(g, clientRect.X + leftWidth, clientRect.Y, rightWidth, clientRect.Height);
    }

    private void DrawSpectrum(Graphics g, int x, int y, int width, int height)
    {
        if (_spectrumDb.Length == 0) return;

        // Grid lines every 2 kHz and 20 dB
        using var gridPen = new Pen(Color.FromArgb(40, 60, 80), 1.0f);
        using var textBrush = new SolidBrush(Color.FromArgb(150, 160, 170));

        for (int freq = 0; freq <= 12000; freq += 2000)
        {
            int xPos = x + (int)((freq / 12000.0) * width);
            g.DrawLine(gridPen, xPos, y, xPos, y + height);
            g.DrawString($"{freq / 1000}k", Font, textBrush, xPos - 15, y + 5);
        }

        for (int db = -80; db <= 0; db += 20)
        {
            int yPos = y + height - (int)((db + 80.0) / 80.0 * height);
            g.DrawLine(gridPen, x, yPos, x + width, yPos);
            g.DrawString($"{db}dB", Font, textBrush, x + 5, yPos - 10);
        }

        // Draw FFT curve in bright cyan with translucent fill
        if (_spectrumDb.Length > 0)
        {
            var points = new Point[width];
            for (int i = 0; i < width && i < _spectrumDb.Length; i++)
            {
                int xPos = x + i;
                double dbValue = _spectrumDb[i];
                int yPos = y + height - (int)((dbValue + 80.0) / 80.0 * height);
                yPos = Math.Max(y, Math.Min(y + height - 1, yPos));
                points[i] = new Point(xPos, yPos);
            }

            using var curvePen = new Pen(Color.Cyan, 1.5f);
            using var fillBrush = new SolidBrush(Color.FromArgb(60, Color.Cyan));
            g.FillPolygon(fillBrush, points);
            g.DrawCurve(curvePen, points);

            // Vertical dashed yellow marker at detected bandwidth cutoff
            if (_estimatedBandwidthHz > 0)
            {
                int markerX = x + (int)((_estimatedBandwidthHz / 12000.0) * width);
                markerX = Math.Max(x, Math.Min(x + width - 1, markerX));
                using var markerPen = new Pen(Color.Yellow, 2.0f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                g.DrawLine(markerPen, markerX, y, markerX, y + height);
                g.DrawString($"RF BW: {_estimatedBandwidthHz / 1000:F1} kHz", Font, 
                    new SolidBrush(Color.Yellow), markerX + 5, y + 10);
            }
        }
    }

    private void DrawHistogram(Graphics g, int x, int y, int width, int height)
    {
        if (_symbolHistogram.Length == 0) return;

        // Reference lines for C4FM levels (-3, -1, +1, +3)
        using var refPen = new Pen(Color.FromArgb(100, 150, 100), 1.0f);
        float[] referenceLevels = new float[] { -3f, -1f, 1f, 3f };

        foreach (var level in referenceLevels)
        {
            int yPos = y + height - (int)(((level + 3.5) / 7.0) * height);
            g.DrawLine(refPen, x, yPos, x + width, yPos);
        }

        // Draw histogram bars horizontally
        using var barBrush = new SolidBrush(Color.FromArgb(200, 100, 200));
        float maxBinValue = _symbolHistogram.Max() > 0 ? _symbolHistogram.Max() : 1f;

        for (int i = 0; i < _symbolHistogram.Length; i++)
        {
            float binValue = _symbolHistogram[i];
            int barHeight = (int)((binValue / maxBinValue) * (height - 20));
            int xPos = x + 10 + i * (width - 20) / _symbolHistogram.Length;
            int yPos = y + height - 10 - barHeight;

            g.FillRectangle(barBrush, xPos, yPos, (width - 20) / _symbolHistogram.Length, barHeight);
        }

        // Label axis (drawn inside control bounds to avoid clipping)
        using var labelBrush = new SolidBrush(Color.FromArgb(150, 160, 170));
        g.DrawString("4-FSK Symbol Amplitude", Font, labelBrush, x + width / 2 - 55, y + 5);
        g.DrawString("-3  -1   0   1   3", Font, labelBrush, x + width / 2 - 45, y + 20);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _updateTimer != null)
        {
            _updateTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
