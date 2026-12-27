using System.Drawing.Drawing2D;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>Observed closes relative to their running peak. Calendar markers are date context, not causes.</summary>
internal sealed class DrawdownChart : Control
{
    internal IReadOnlyList<DrawdownObservation> Points{get;private set;}=Array.Empty<DrawdownObservation>();
    internal IReadOnlyList<EconomicEvent> Events{get;private set;}=Array.Empty<EconomicEvent>();
    internal string InstrumentLabel{get;private set;}="";
    internal string InstrumentKey{get;private set;}="";
    internal int SelectedObservation{get;private set;}=-1;
    private readonly ToolTip tip=new(){ShowAlways=true};
    public DrawdownChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        TabStop=true;AccessibleRole=AccessibleRole.Graphic;AccessibleName=Loc.T("analyticsR5.risk");
    }
    internal void SetData(string key,string label,IReadOnlyList<DrawdownObservation> points,IReadOnlyList<EconomicEvent> events)
    {
        // Never render calendar markers outside the actual observed interval.
        events=points.Count<2?Array.Empty<EconomicEvent>():events
            .Where(v=>EventDay(v)>=points[0].Day&&EventDay(v)<=points[^1].Day)
            .OrderBy(EventDay).Take(50).ToArray();
        bool same=StringComparer.OrdinalIgnoreCase.Equals(InstrumentKey,key);
        if(same&&InstrumentLabel==label&&Points.SequenceEqual(points)&&Events.SequenceEqual(events))
        { Describe();Invalidate();return; }
        DateOnly? retained=same&&SelectedObservation>=0&&SelectedObservation<Points.Count?Points[SelectedObservation].Day:null;
        bool followedLatest=SelectedObservation==Points.Count-1;
        InstrumentKey=key;InstrumentLabel=label;Points=points;Events=events;
        // A historical inspection survives refresh; the live edge continues following new observations.
        SelectedObservation=points.Count==0?-1:retained is {} day&&!followedLatest?NearestDay(day.DayNumber):points.Count-1;
        tip.SetToolTip(this,null);Describe();Invalidate();
    }

    private int NearestDay(double day)
    {
        if(Points.Count==0)return -1;
        int lo=0,hi=Points.Count-1;
        while(lo<hi)
        {
            int mid=lo+(hi-lo)/2;
            if(Points[mid].Day.DayNumber<day)lo=mid+1;else hi=mid;
        }
        return lo>0&&day-Points[lo-1].Day.DayNumber<=Points[lo].Day.DayNumber-day?lo-1:lo;
    }
    private string Detail=>SelectedObservation<0||SelectedObservation>=Points.Count?"":
        $"{Points[SelectedObservation].Day:yyyy-MM-dd} · {Points[SelectedObservation].Close:0.####} · {-Points[SelectedObservation].LossPercent:0.00}%";
    internal string SelectedCalendarContext=>SelectedObservation>=0&&SelectedObservation<Points.Count
        ?FormatEvents(Events.Where(v=>EventDay(v)==Points[SelectedObservation].Day).ToArray()):"";
    private static string FormatEvents(IReadOnlyList<EconomicEvent> events)=>events.Count==0?"":"\n"+
        string.Join("\n",events.Take(3).Select(v=>$"{EventDay(v):yyyy-MM-dd} · {v.Title} · {v.Source}"))+
        (events.Count>3?"\n…":"");
    private void Describe()=>AccessibleDescription=InstrumentLabel+" · "+Detail+
        " · "+Loc.T("analyticsDetail.riskVisual",Events.Count)+SelectedCalendarContext;
    private string Legend=>Loc.T("analyticsDetail.riskVisual",Events.Count);
    private int LegendHeight=>Math.Max(Font.Height,TextRenderer.MeasureText(Legend,Font,
        new Size(Math.Max(1,Width-16),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height);
    private int DateLabelHeight=>Width<390?Font.Height*2+6:Font.Height+4;
    private Rectangle Plot=>new(Math.Max(60,Font.Height*4+10),Font.Height*2+12,
        Math.Max(0,Width-Math.Max(60,Font.Height*4+10)-18),
        Math.Max(0,Height-Font.Height*2-12-DateLabelHeight-LegendHeight-14));
    private float X(DateOnly day,Rectangle plot)=>plot.Left+(float)((day.DayNumber-Points[0].Day.DayNumber)/(double)Math.Max(1,Points[^1].Day.DayNumber-Points[0].Day.DayNumber)*plot.Width);
    private static DateOnly EventDay(EconomicEvent e)=>e.ScheduledDate??DateOnly.FromDateTime(e.StartsAt.UtcDateTime);
    internal void SelectPoint(int index)
    {
        if(Points.Count==0)return;
        index=Math.Clamp(index,0,Points.Count-1);
        if(SelectedObservation==index)return;
        SelectedObservation=index;tip.SetToolTip(this,null);Describe();Invalidate();
    }
    protected override bool IsInputKey(Keys keyData)=>((keyData&Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Home or Keys.End)||base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if(!Focused||e.Handled||e.Control||e.Alt||e.KeyCode is not (Keys.Left or Keys.Right or Keys.Home or Keys.End))return;
        SelectPoint(e.KeyCode switch{Keys.Home=>0,Keys.End=>Points.Count-1,Keys.Left=>SelectedObservation-1,_=>SelectedObservation+1});e.Handled=e.SuppressKeyPress=true;
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Focus();}
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);var plot=Plot;
        if(Points.Count<2||plot.Width<20||!plot.Contains(e.Location))
        {
            tip.SetToolTip(this,null);return;
        }
        double day=Points[0].Day.DayNumber+(e.X-plot.Left)/(double)plot.Width*(Points[^1].Day.DayNumber-Points[0].Day.DayNumber);
        SelectPoint(NearestDay(day));
        var nearby=Events.Where(v=>Math.Abs(X(EventDay(v),plot)-e.X)<=6).ToArray();
        var text=Detail+FormatEvents(nearby);
        if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        tip.SetToolTip(this,null);base.OnMouseLeave(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;var hc=SystemInformation.HighContrast;
        var surface=hc?SystemColors.Window:Theme.Surface;var ink=hc?SystemColors.WindowText:Theme.Text;
        var accent=hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.Accent,surface);
        g.Clear(surface);g.SmoothingMode=SmoothingMode.AntiAlias;
        if(Width<20||Height<20)return;
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
        using var bold=new Font(Font,FontStyle.Bold);
        if(Points.Count<2)
        {
            TextRenderer.DrawText(g,Loc.T("analyticsR5.notEnough"),Font,ClientRectangle,ink,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);return;
        }
        var plot=Plot;var worst=Points.MaxBy(v=>v.LossPercent);
        TextRenderer.DrawText(g,InstrumentLabel+" · "+Loc.T("analyticsDetail.drawdown",worst.LossPercent.ToString("0.00")),bold,
            new Rectangle(8,3,Math.Max(1,Width-16),Font.Height+3),ink,flags);
        TextRenderer.DrawText(g,Detail,Font,new Rectangle(8,Font.Height+7,Math.Max(1,Width-16),Font.Height+3),ink,flags);
        if(plot.Width<30||plot.Height<20)
        {
            TextRenderer.DrawText(g,Legend,Font,new Rectangle(8,Font.Height*2+12,Math.Max(1,Width-16),Math.Max(1,Height-Font.Height*2-16)),ink,TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            return;
        }
        double max=Math.Max(1,worst.LossPercent);
        float Y(double loss)=>plot.Top+(float)(loss/max*plot.Height);
        using var grid=new Pen(hc?SystemColors.GrayText:Theme.Border){DashStyle=DashStyle.Dot};
        for(int i=0;i<=4;i++)
        {
            double loss=max*i/4;float y=Y(loss);
            g.DrawLine(grid,plot.Left,y,plot.Right,y);
            TextRenderer.DrawText(g,(-loss).ToString("0.0")+"%",Font,new Rectangle(1,(int)y-Font.Height/2,plot.Left-5,Font.Height),ink,flags|TextFormatFlags.Right);
        }
        using var marker=new Pen(hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.TextMuted,surface),1.2f){DashStyle=DashStyle.Dot};
        foreach(var day in Events.Select(EventDay).Distinct())
        {
            float x=X(day,plot);g.DrawLine(marker,x,plot.Top,x,plot.Bottom);
        }
        using var stroke=new Pen(accent,2);using var gap=new Pen(accent,1.3f){DashStyle=DashStyle.Dash};
        using var dot=new SolidBrush(accent);
        for(int i=0;i<Points.Count;i++)
        {
            var point=Points[i];float x=X(point.Day,plot),y=Y(point.LossPercent);
            if(i>0)
            {
                var prev=Points[i-1];
                g.DrawLine(point.Day.DayNumber-prev.Day.DayNumber==1?stroke:gap,X(prev.Day,plot),Y(prev.LossPercent),x,y);
            }
            g.FillEllipse(dot,x-2,y-2,4,4);
        }
        if(SelectedObservation>=0&&SelectedObservation<Points.Count)
        {
            var point=Points[SelectedObservation];float x=X(point.Day,plot),y=Y(point.LossPercent);
            using var highlight=new Pen(ink,1.5f);g.DrawLine(highlight,x,plot.Top,x,plot.Bottom);g.DrawEllipse(highlight,x-5,y-5,10,10);
        }
        TextRenderer.DrawText(g,Points[0].Day.ToString("yyyy-MM-dd"),Font,new Rectangle(plot.Left,plot.Bottom+3,plot.Width,Font.Height+2),ink,flags|TextFormatFlags.Left);
        TextRenderer.DrawText(g,Points[^1].Day.ToString("yyyy-MM-dd"),Font,new Rectangle(plot.Left,plot.Bottom+3+(Width<390?Font.Height+2:0),plot.Width,Font.Height+2),ink,flags|TextFormatFlags.Right);
        TextRenderer.DrawText(g,Legend,Font,
            new Rectangle(8,plot.Bottom+DateLabelHeight+6,Math.Max(1,Width-16),Math.Max(1,Height-plot.Bottom-DateLabelHeight-6)),ink,
            TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|(Loc.IsRtl?TextFormatFlags.RightToLeft|TextFormatFlags.Right:TextFormatFlags.Left));
        if(Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-2,-2));
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
}
