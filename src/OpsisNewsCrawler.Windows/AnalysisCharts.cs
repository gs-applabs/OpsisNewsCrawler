using System.Drawing.Drawing2D;
using System.Globalization;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

internal static class ChartColors
{
    public static readonly Color Up = Color.FromArgb(46, 170, 98);
    public static readonly Color Down = Color.FromArgb(224, 76, 76);
}

/// <summary>Candlestick chart of daily candles with the 20- and 50-day averages. Hover shows the day's open, high, low, close.</summary>
internal sealed class CandleChart : Control
{
    private IReadOnlyList<Candle> candles = Array.Empty<Candle>();
    private int hover = -1;
    private string emptyText = "";
    private double?[] sma20 = [], sma50 = [];
    private (double Upper, double Lower)?[] bands = [];
    private MacdSeries? macd;
    private bool bandMode, macdMode;

    public CandleChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI", 9f);
        MinimumSize = new Size(300, 240);
    }

    /// <summary>All stored candles; <paramref name="show"/> says how many of the newest ones are drawn (the averages use all).</summary>
    public void SetData(IReadOnlyList<Candle> all, int show, string empty)
    {
        var count = Math.Max(5, show);
        var changed = !candles.SequenceEqual(all);
        if (!changed && Shown == count && emptyText == empty) return;
        if (changed)
        {
            candles = all.ToArray();
            sma20 = new double?[candles.Count];
            sma50 = new double?[candles.Count];
            for (var i = 0; i < candles.Count; i++)
            {
                sma20[i] = SmaAt(candles, i, 20);
                sma50[i] = SmaAt(candles, i, 50);
            }
            bands = [];
            macd = null;
            hover = -1;
        }
        Shown = count;
        if (hover < Math.Max(0, candles.Count - Shown)) hover = -1;
        emptyText = empty;
        Invalidate();
    }

    private int Shown { get; set; } = 60;

    /// <summary>Bollinger bands: the 20-day average plus and minus two standard deviations.</summary>
    public bool ShowBands
    {
        get => bandMode;
        set { if (bandMode == value) return; bandMode = value; Invalidate(); }
    }

    private void EnsureBands()
    {
        if (bands.Length == candles.Count) return;
        bands = new (double Upper, double Lower)?[candles.Count];
        for (var i = 0; i < bands.Length; i++) bands[i] = BandAt(i);
    }

    private (double Upper, double Lower)? BandAt(int index)
    {
        if (index + 1 < 20) return null;
        double sum = 0;
        for (var i = index - 19; i <= index; i++) sum += (double)candles[i].Close;
        var mean = sum / 20;
        double sq = 0;
        for (var i = index - 19; i <= index; i++) { var d = (double)candles[i].Close - mean; sq += d * d; }
        var sd = Math.Sqrt(sq / 20);
        return (mean + 2 * sd, mean - 2 * sd);
    }

    private static double? SmaAt(IReadOnlyList<Candle> c, int index, int period)
    {
        if (index + 1 < period) return null;
        double sum = 0;
        for (var i = index - period + 1; i <= index; i++) sum += (double)c[i].Close;
        return sum / period;
    }

    /// <summary>A second panel under the price with the MACD lines and histogram.</summary>
    public bool ShowMacd
    {
        get => macdMode;
        set { if (macdMode == value) return; macdMode = value; Invalidate(); }
    }

    private Rectangle Plot
    {
        get
        {
            int side=Math.Max(64,Font.Height*4+8), margin=Math.Max(12,DeviceDpi*12/96);
            var h=Math.Max(1,Height-margin-Font.Height*2-12);
            return new(side,margin,Math.Max(1,Width-side-margin),ShowMacd?Math.Max(1,(int)(h*0.65)):h);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var count = Math.Min(Shown, candles.Count);
        if (count == 0) return;
        var plot = Plot;
        var h = HitCandle(plot, e.Location, candles.Count, count);
        if (h == hover) return;
        hover = h;
        Invalidate();
    }

    internal static int HitCandle(Rectangle plot, Point point, int total, int shown)
    {
        var count = Math.Min(total, shown);
        if (count <= 0 || !plot.Contains(point) || plot.Width <= 0) return -1;
        return total - count + (int)((long)(point.X - plot.Left) * count / plot.Width);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = -1;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        using var border = new Pen(Theme.Border);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        var count = Math.Min(Shown, candles.Count);
        if (count < 1)
        {
            TextRenderer.DrawText(g, emptyText, Font, new Rectangle(20, 20, Width - 40, Height - 40), Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        var first = candles.Count - count;
        if (ShowBands) EnsureBands();
        var plot = Plot;
        if(plot.Width<20||plot.Height<20)return;
        double lo = double.MaxValue, hi = double.MinValue;
        for (var i = first; i < candles.Count; i++)
        {
            lo = Math.Min(lo, (double)candles[i].Low);
            hi = Math.Max(hi, (double)candles[i].High);
            if (sma20[i] is { } fast) { lo = Math.Min(lo, fast); hi = Math.Max(hi, fast); }
            if (sma50[i] is { } slow) { lo = Math.Min(lo, slow); hi = Math.Max(hi, slow); }
            if (ShowBands && bands[i] is { } band) { lo = Math.Min(lo, band.Lower); hi = Math.Max(hi, band.Upper); }
        }
        if (hi <= lo) { hi = lo + Math.Max(0.01, Math.Abs(lo) * 0.01); lo -= (hi - lo) * 0.5; }
        var pad = (hi - lo) * 0.06; lo -= pad; hi += pad;
        float Y(double v) => plot.Bottom - (float)((v - lo) / (hi - lo) * plot.Height);

        // grid and price labels
        var decimals = hi < 10 ? 3 : hi < 1000 ? 2 : 0;
        using (var grid = new Pen(Color.FromArgb(60, Theme.Border), 1) { DashStyle = DashStyle.Dot })
            for (var k = 0; k <= 4; k++)
            {
                var v = lo + (hi - lo) * k / 4;
                var y = Y(v);
                g.DrawLine(grid, plot.Left, y, plot.Right, y);
                TextRenderer.DrawText(g, v.ToString("N" + decimals, CultureInfo.CurrentCulture), Font, new Rectangle(2, (int)y - 9, plot.Left - 6, 18), Theme.TextMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

        // Bollinger bands behind everything else
        if (ShowBands)
        {
            var up = new List<PointF>(); var down = new List<PointF>();
            for (var i = first; i < candles.Count; i++)
                if (bands[i] is { } band)
                {
                    var bx = plot.Left + (float)((i - first + 0.5) * plot.Width / count);
                    up.Add(new PointF(bx, Y(band.Upper))); down.Add(new PointF(bx, Y(band.Lower)));
                }
            if (up.Count > 1)
            {
                var poly = up.Concat(Enumerable.Reverse(down)).ToArray();
                using (var fillBrush = new SolidBrush(Color.FromArgb(34, 160, 120, 230))) g.FillPolygon(fillBrush, poly);
                using var bandPen = new Pen(Color.FromArgb(150, 160, 120, 230), 1.2f);
                g.DrawLines(bandPen, up.ToArray());
                g.DrawLines(bandPen, down.ToArray());
            }
        }

        // averages
        foreach (var (period, color) in new[] { (20, Color.FromArgb(230, 170, 40)), (50, Color.FromArgb(120, 150, 240)) })
        {
            var pts = new List<PointF>();
            for (var i = first; i < candles.Count; i++)
                if ((period == 20 ? sma20[i] : sma50[i]) is { } v) pts.Add(new PointF(plot.Left + (float)((i - first + 0.5) * plot.Width / count), Y(v)));
            if (pts.Count > 1) using (var pen = new Pen(color, 1.6f)) g.DrawLines(pen, pts.ToArray());
        }

        // candles
        var slot = plot.Width / (double)count;
        var body = (float)Math.Clamp(slot * 0.64, 2, 24);
        for (var i = first; i < candles.Count; i++)
        {
            var c = candles[i];
            var x = plot.Left + (float)((i - first + 0.5) * slot);
            var color = SystemInformation.HighContrast ? SystemColors.WindowText : c.Close >= c.Open ? ChartColors.Up : ChartColors.Down;
            using var pen = new Pen(c.Exact ? color : Color.FromArgb(150, color), 1.4f);
            g.DrawLine(pen, x, Y((double)c.High), x, Y((double)c.Low));
            var top = Y((double)Math.Max(c.Open, c.Close)); var bottom = Y((double)Math.Min(c.Open, c.Close));
            var rect = new RectangleF(x - body / 2, top, body, Math.Max(1.5f, bottom - top));
            if (c.Exact && (!SystemInformation.HighContrast || c.Close < c.Open)) { using var brush = new SolidBrush(color); g.FillRectangle(brush, rect); }
            else g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);   // hollow: only sampled, not the exact open/high/low
            if (i == hover) { using var hl = new Pen(Color.FromArgb(120, Theme.Text), 1) { DashStyle = DashStyle.Dash }; g.DrawLine(hl, x, plot.Top, x, plot.Bottom); }
        }

        // MACD panel
        if (ShowMacd && candles.Count > 0)
        {
            var macdPlot = new Rectangle(plot.Left, plot.Bottom + 22, plot.Width, Math.Max(10, Height - 14 - 30 - plot.Height - 22 - 8));
            var m = macd ??= Technical.Macd(candles.Select(c => c.Close).ToList());
            double mlo = double.MaxValue, mhi = double.MinValue;
            for (var i = first; i < candles.Count; i++)
                foreach (var v in new[] { m.Macd[i], m.Signal[i], m.Histogram[i], 0 })
                    if (!double.IsNaN(v)) { mlo = Math.Min(mlo, v); mhi = Math.Max(mhi, v); }
            if (mhi <= mlo) { mhi = mlo + 1; }
            var mpad = (mhi - mlo) * 0.1; mlo -= mpad; mhi += mpad;
            float MY(double v) => macdPlot.Bottom - (float)((v - mlo) / (mhi - mlo) * macdPlot.Height);
            using (var frame = new Pen(Color.FromArgb(70, Theme.Border))) g.DrawRectangle(frame, macdPlot);
            using (var zero = new Pen(Color.FromArgb(90, Theme.TextMuted)) { DashStyle = DashStyle.Dot }) g.DrawLine(zero, macdPlot.Left, MY(0), macdPlot.Right, MY(0));
            var barW = (float)Math.Clamp(slot * 0.6, 1.5, 14);
            for (var i = first; i < candles.Count; i++)
            {
                if (double.IsNaN(m.Histogram[i])) continue;
                var x = macdPlot.Left + (float)((i - first + 0.5) * slot);
                var y0 = MY(0); var y1 = MY(m.Histogram[i]);
                using var hb = new SolidBrush(Color.FromArgb(150, m.Histogram[i] >= 0 ? ChartColors.Up : ChartColors.Down));
                g.FillRectangle(hb, x - barW / 2, Math.Min(y0, y1), barW, Math.Max(1f, Math.Abs(y1 - y0)));
            }
            foreach (var (series, color) in new[] { (m.Macd, Theme.Accent), (m.Signal, Color.FromArgb(230, 170, 40)) })
            {
                var pts = new List<PointF>();
                for (var i = first; i < candles.Count; i++)
                    if (!double.IsNaN(series[i])) pts.Add(new PointF(macdPlot.Left + (float)((i - first + 0.5) * slot), MY(series[i])));
                if (pts.Count > 1) { using var pen = new Pen(color, 1.5f); g.DrawLines(pen, pts.ToArray()); }
            }
            TextRenderer.DrawText(g, "MACD 12·26·9", Font, new Rectangle(macdPlot.Left + 4, macdPlot.Top + 1, 160, 16), Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }

        // day labels
        var step = Math.Max(1, count / 6);
        for (var i = first; i < candles.Count; i += step)
        {
            var x = plot.Left + (float)((i - first + 0.5) * slot);
            TextRenderer.DrawText(g, DayText(candles[i].Day), Font, new Rectangle((int)x - 30, ShowMacd ? Height - 24 : plot.Bottom + 4, 60, 18), Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        }

        if (hover >= 0 && hover < candles.Count)
        {
            var c = candles[hover];
            var text = $"{DayText(c.Day, true)}   O {c.Open.ToString("N" + decimals, CultureInfo.CurrentCulture)}   H {c.High.ToString("N" + decimals, CultureInfo.CurrentCulture)}   L {c.Low.ToString("N" + decimals, CultureInfo.CurrentCulture)}   C {c.Close.ToString("N" + decimals, CultureInfo.CurrentCulture)}"
                       + (c.Exact ? "" : "   ~");
            var size = TextRenderer.MeasureText(text, Font);
            var box = new Rectangle(plot.Left + 4, plot.Top + 4,
                Math.Max(1, Math.Min(size.Width + 14, plot.Width - 8)), size.Height + 8);
            using (var brush = new SolidBrush(Color.FromArgb(235, Theme.Background))) g.FillRectangle(brush, box);
            g.DrawRectangle(border, box);
            TextRenderer.DrawText(g, text, Font, box, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    private static string DayText(string day, bool year = false) =>
        DateTime.TryParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString(year ? "dd/MM/yyyy" : "dd/MM") : day;
}

/// <summary>Two lines on one scale (the strategy and buy &amp; hold), both starting at 100.</summary>
internal sealed class LineChart : Control
{
    private IReadOnlyList<double> a = Array.Empty<double>(), b = Array.Empty<double>();
    private IndexedPriceComparison? comparison;
    private bool comparisonMode;

    public LineChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI", 9f);
    }

    internal static IEnumerable<(int Start, int Length)> FiniteRuns(IReadOnlyList<double> series)
    {
        var start = 0;
        while (start < series.Count)
        {
            while (start < series.Count && !double.IsFinite(series[start])) start++;
            var end = start;
            while (end < series.Count && double.IsFinite(series[end])) end++;
            if (end > start) yield return (start, end - start);
            start = end;
        }
    }

    public string NameA { get; set; } = "";
    public string NameB { get; set; } = "";

    public void SetData(IReadOnlyList<double> strategy, IReadOnlyList<double> buyHold)
    {
        if(!comparisonMode&&a.SequenceEqual(strategy)&&b.SequenceEqual(buyHold))return;
        comparisonMode=false;comparison=null;
        a=strategy.ToArray();b=buyHold.ToArray();Invalidate();
    }

    public void SetComparison(IndexedPriceComparison? value)
    {
        if(comparisonMode&&comparison is not null&&value is not null&&
            comparison.Days.SequenceEqual(value.Days)&&comparison.Lines.Count==value.Lines.Count&&
            comparison.Lines.Zip(value.Lines).All(p=>p.First.Key==p.Second.Key&&p.First.Label==p.Second.Label&&
                p.First.Values.SequenceEqual(p.Second.Values)))return;
        comparisonMode=true;comparison=value;Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        using var border = new Pen(Theme.Border);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        var hc=SystemInformation.HighContrast;
        var surface=hc?SystemColors.Window:Theme.Surface;
        var ink=hc?SystemColors.WindowText:Theme.Text;
        if(hc)g.Clear(surface);
        IReadOnlyList<IndexedPriceLine> data=comparisonMode?(comparison?.Lines??Array.Empty<IndexedPriceLine>()):
            new[]{new IndexedPriceLine("a",NameA,a),new IndexedPriceLine("b",NameB,b)};
        var finite=data.SelectMany(s=>s.Values).Where(double.IsFinite).ToArray();
        if(finite.Length==0)
        {
            TextRenderer.DrawText(g,Loc.T("analyticsR5.notEnough"),Font,ClientRectangle,ink,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
            return;
        }
        var dates=comparisonMode?comparison?.Days:null;
        int side=Math.Max(60,Font.Height*4+8),legendHeight=Font.Height*(data.Count+(dates is null?0:1))+16;
        var plot=new Rectangle(side,12,Width-side-14,Height-12-legendHeight);
        if(plot.Width<20||plot.Height<20)return;
        double lo=finite.Min(),hi=finite.Max();
        if(hi-lo<1){hi+=1;lo-=1;}
        float Y(double v)=>plot.Bottom-(float)((v-lo)/(hi-lo)*plot.Height);
        using(var grid=new Pen(hc?SystemColors.GrayText:Theme.Border){DashStyle=DashStyle.Dot})
            for(var k=0;k<=3;k++)
            {
                var v=lo+(hi-lo)*k/3;var y=Y(v);
                g.DrawLine(grid,plot.Left,y,plot.Right,y);
                TextRenderer.DrawText(g,v.ToString(hi-lo<10?"0.00":"0.#"),Font,new Rectangle(2,(int)y-Font.Height/2,plot.Left-6,Font.Height),ink,
                    TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
            }
        float X(int index,int count)
        {
            if(dates is not null&&dates.Count==count&&count>1)
                return plot.Left+(float)((dates[index].DayNumber-dates[0].DayNumber)/(double)Math.Max(1,dates[^1].DayNumber-dates[0].DayNumber)*plot.Width);
            return count<=1?plot.Left+plot.Width/2f:plot.Left+(float)(index*(double)plot.Width/(count-1));
        }
        var colors=new[]{Theme.Accent,Theme.TextMuted,Color.FromArgb(211,143,45),Color.FromArgb(146,119,221),Color.FromArgb(44,165,155)};
        var dashes=new[]{DashStyle.Solid,DashStyle.Dash,DashStyle.Dot,DashStyle.DashDot,DashStyle.DashDotDot};
        Color SeriesColor(int i)=>hc?SystemColors.WindowText:GalleryColorContrast.Readable(colors[i%colors.Length],surface);
        for(int i=data.Count-1;i>=0;i--)
        {
            var series=data[i].Values;
            using var pen=new Pen(SeriesColor(i),i==0?2.3f:1.9f){DashStyle=dashes[i%dashes.Length]};
            using var dot=new SolidBrush(pen.Color);
            foreach(var (start,length) in FiniteRuns(series))
            {
                var pts=Enumerable.Range(start,length).Select(j=>new PointF(X(j,series.Count),Y(series[j]))).ToArray();
                if(pts.Length>1)g.DrawLines(pen,pts);
                if(pts.Length==1||dates is not null&&series.Count<=60)
                    foreach(var p in pts)g.FillEllipse(dot,p.X-2.5f,p.Y-2.5f,5,5);
            }
        }
        int legendY=plot.Bottom+5;
        if(dates is {Count:>0})
        {
            TextRenderer.DrawText(g,dates[0].ToString("dd/MM/yyyy"),Font,new Rectangle(plot.Left,legendY,plot.Width,Font.Height),ink,TextFormatFlags.Left|TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g,dates[^1].ToString("dd/MM/yyyy"),Font,new Rectangle(plot.Left,legendY,plot.Width,Font.Height),ink,TextFormatFlags.Right|TextFormatFlags.NoPrefix);
            legendY+=Font.Height+3;
        }
        for(int i=0;i<data.Count;i++)
        {
            int y=legendY+i*Font.Height;
            using var marker=new Pen(SeriesColor(i),2){DashStyle=dashes[i%dashes.Length]};
            g.DrawLine(marker,plot.Left,y+Font.Height/2,plot.Left+19,y+Font.Height/2);
            var label=data[i].Label;
            if(dates is not null&&data[i].Values.Count>0)
                label+=" · "+(data[i].Values[^1]-100d).ToString("+0.00;-0.00;0.00")+"%";
            TextRenderer.DrawText(g,label,Font,new Rectangle(plot.Left+25,y,Math.Max(1,plot.Width-25),Font.Height),
                ink,TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>A half-circle gauge from fear (red) to greed (green) with a needle and the score in the middle.</summary>
internal sealed class FearGreedGauge : Control
{
    private double? score;
    private string label = "";

    public FearGreedGauge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(380, 300);
    }

    internal static double? ValidScore(double? value) =>
        value is { } v && double.IsFinite(v) && v >= 0 && v <= 100 ? v : null;

    public void SetValue(double? value, string text)
    {
        value = ValidScore(value);
        if (score == value && label == text) return;
        score = value; label = text; Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        if(Width<100||Height<100)return;
        var hc=SystemInformation.HighContrast;
        var ink=hc?SystemColors.WindowText:Theme.Text;
        var radius = Math.Max(20, Math.Min((Width - 40) / 2, Height - 95));
        var size = radius * 2;
        var arc = new Rectangle((Width - size) / 2, 20, size, size);
        var colors = new[] { Color.FromArgb(214, 66, 66), Color.FromArgb(232, 140, 60), Color.FromArgb(220, 200, 70), Color.FromArgb(140, 200, 80), Color.FromArgb(46, 170, 98) };
        for (var i = 0; i < 5; i++)
        {
            using var pen = new Pen(hc?SystemColors.WindowText:colors[i], Math.Clamp(radius/7f,8,22)) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
            g.DrawArc(pen, arc, 180 + i * 36 + 1, 34);
        }
        var cx = arc.Left + arc.Width / 2f; var cy = arc.Top + arc.Height / 2f;
        if (score is { } s)
        {
            var angle = Math.PI * (1 - s / 100.0);
            var r = Math.Max(4,arc.Width/2f-Math.Clamp(radius/5f,14,34));
            using var needle = new Pen(ink,3f) { EndCap = LineCap.Round };
            g.DrawLine(needle, cx, cy, cx + (float)(Math.Cos(angle) * r), cy - (float)(Math.Sin(angle) * r));
            using var hub = new SolidBrush(ink);
            g.FillEllipse(hub, cx - 7, cy - 7, 14, 14);
            using var scoreFont = new Font("Segoe UI Semibold", 26f);
            TextRenderer.DrawText(g, s.ToString("0"), scoreFont, new Rectangle((int)cx - 70, (int)cy + 8, 140, 46), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        }
        using var labelFont = new Font("Segoe UI Semibold", 11f);
        TextRenderer.DrawText(g, label, labelFont, new Rectangle(0, (int)cy + (score is null ? 10 : 54), Width, 28), hc?SystemColors.WindowText:score is null?Theme.TextMuted:Theme.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}
