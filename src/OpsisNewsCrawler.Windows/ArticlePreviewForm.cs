using OpsisNewsCrawler.Core;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// Small card that appears next to the ticker while the mouse rests on a news item:
/// picture, source and time, title and the first lines of the article. It never takes focus.
/// </summary>
internal sealed class ArticlePreviewForm : Form
{
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int CardWidth = 400;
    private const int Pad = 14;
    private const int ImageHeight = 170;
    private const int MaxSummaryLines = 6;
    private const int MaxImageBytes = 4 * 1024 * 1024;
    private const int MaxCachedImages = 24;

    private static readonly HttpClient Http = CreateClient();
    private static readonly Dictionary<string, Bitmap> ImageCache = new();
    private static readonly Queue<string> ImageOrder = new();
    private static readonly object CacheGate=new();

    private const TextFormatFlags WrapFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private const TextFormatFlags LineFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

    private readonly Font metaFont = new("Segoe UI", 8.5f);
    private readonly Font titleFont = new("Segoe UI Semibold", 11f);
    private readonly Font bodyFont = new("Segoe UI", 9.5f);

    private NewsItem? item;
    private Bitmap? image;
    private bool imageLoading;
    private Rectangle anchor;
    private bool above = true;
    private CancellationTokenSource? cts;

    private Rectangle imageRect, metaRect, titleRect, bodyRect, hintRect;
    private string meta = "";
    private string body = "";

    public ArticlePreviewForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Surface;
        DoubleBuffered = true;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new OpsisNewsCrawler.Core.RedirectGuardHandler(publicOnly: true)) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = MaxImageBytes };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; OpsisNewsCrawler/0.6)");
        return client;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    /// <summary>Shows the card for an item. <paramref name="anchorScreen"/> is the item's rectangle in screen coordinates.</summary>
    public void ShowFor(NewsItem newItem, Rectangle anchorScreen, bool preferAbove)
    {
        CancelImageLoad();
        BackColor=SystemInformation.HighContrast?SystemColors.Window:Theme.Surface;
        item = newItem;
        anchor = anchorScreen;
        above = preferAbove;
        image?.Dispose();
        image = null;
        imageLoading = false;

        var time = newItem.PublishedAt == DateTimeOffset.MinValue
            ? ""
            : " · " + newItem.PublishedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        meta = HistoryFeedPresentation.IsHistory(newItem)?HistoryFeedPresentation.DetailLabel(newItem):newItem.Source + time;
        body = newItem.Summary is { Length: > 0 } s && !s.StartsWith(newItem.Title, StringComparison.OrdinalIgnoreCase) ? s : "";
        // why the program thinks this is urgent ("3 sources in 4 min · official warning")
        if (newItem.Why is { Length: > 0 } why) body = Loc.T("why.prefix", why) + (body.Length > 0 ? "\n" + body : "");
        var evidence = ArticleEvidenceFormatter.Summary(newItem, Loc.IsGreek);
        if (evidence.Length > 0) body = evidence + (body.Length > 0 ? "\n" + body : "");

        if (NetGuard.IsPublicHttpUrl(newItem.ImageUrl))
        {
            lock(CacheGate)
                if(ImageCache.TryGetValue(newItem.ImageUrl!,out var cached))image=new Bitmap(cached);
            if(image is null)
            {
                imageLoading = true;
                cts = new CancellationTokenSource();
                _ = LoadImageAsync(newItem, cts.Token);
            }
        }

        ComputeLayout();
        PlaceNearAnchor();
        if (!Visible) Show();
        else Invalidate();
    }

    public void HidePreview()
    {
        CancelImageLoad();
        item = null;
        image?.Dispose();image=null;imageLoading=false;
        if (Visible) Hide();
    }

    private void CancelImageLoad()
    {
        if (cts is null) return;
        cts.Cancel();
        cts.Dispose();
        cts = null;
    }

    private async Task LoadImageAsync(NewsItem forItem, CancellationToken token)
    {
        Bitmap? bmp = null;
        try
        {
            if (!NetGuard.IsPublicHttpUrl(forItem.ImageUrl)) throw new InvalidDataException("not a public address");
            using var response = await Http.GetAsync(forItem.ImageUrl!, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaxImageBytes) throw new InvalidDataException("image too large");

            var data = await DownloadPolicy.ReadLimitedBytesAsync(response.Content, MaxImageBytes, token);
            if (data is null) throw new InvalidDataException("image too large");

            using var ms = new MemoryStream(data);
            using var decoded = Image.FromStream(ms);
            bmp = SafeImage.Load(decoded, 800, 600);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException
                                       or ArgumentException or OutOfMemoryException or IOException)
        {
            bmp = null; // formats GDI+ cannot read (e.g. WebP) simply have no picture
        }

        if (token.IsCancellationRequested || IsDisposed || !ReferenceEquals(item, forItem))
        {
            bmp?.Dispose();
            return;
        }

        if(bmp is not null)RememberImage(forItem.ImageUrl!,bmp);
        image?.Dispose();
        image=bmp;
        imageLoading = false;
        ComputeLayout();
        PlaceNearAnchor();
        Invalidate();
    }

    private static void RememberImage(string url, Bitmap bmp)
    {
        lock(CacheGate)
        {
            if(ImageCache.ContainsKey(url))return;
            ImageCache[url]=new Bitmap(bmp); // cache and visible card own different bitmaps
            ImageOrder.Enqueue(url);
            while(ImageOrder.Count>MaxCachedImages)
                if(ImageCache.Remove(ImageOrder.Dequeue(),out var old))old.Dispose();
        }
    }

    private void ComputeLayout()
    {
        if (item is null) return;

        var working=Screen.FromRectangle(anchor).WorkingArea;
        int width=Math.Min(CardWidth,Math.Max(100,working.Width-16));
        int maxHeight=Math.Max(100,working.Height-16);
        var w=Math.Max(1,width-2*Pad);
        var y=Pad;

        if (!string.IsNullOrEmpty(item.ImageUrl) && (image is not null || imageLoading))
        {
            int h=Math.Min(ImageHeight,Math.Max(0,maxHeight/3));
            imageRect=new Rectangle(0,0,width,h);
            y=h+Pad;
        }
        else
        {
            imageRect = Rectangle.Empty;
        }

        var metaHeight = TextRenderer.MeasureText(meta, metaFont, new Size(w, 100), LineFlags).Height;
        metaRect = new Rectangle(Pad, y, w, metaHeight);
        y += metaHeight + 6;

        var titleHeight=Math.Min(TextRenderer.MeasureText(item.Title,titleFont,new Size(w,2000),WrapFlags).Height,
            Math.Max(titleFont.Height,Math.Min(titleFont.Height*5,maxHeight-y-metaFont.Height-Pad-12)));
        titleRect = new Rectangle(Pad, y, w, titleHeight);
        y += titleHeight + 8;

        if (body.Length > 0)
        {
            var bodyHeight = Math.Min(
                TextRenderer.MeasureText(body, bodyFont, new Size(w, 2000), WrapFlags).Height,
                Math.Max(0,Math.Min(bodyFont.Height*MaxSummaryLines,maxHeight-y-metaFont.Height-Pad-10)));
            bodyRect = new Rectangle(Pad, y, w, bodyHeight);
            y += bodyHeight + 10;
        }
        else
        {
            bodyRect = Rectangle.Empty;
        }

        var hintHeight = metaFont.Height;
        hintRect = new Rectangle(Pad, y, w, hintHeight);
        y += hintHeight + Pad;

        ClientSize=new Size(width,Math.Min(maxHeight,y));
    }

    private void PlaceNearAnchor()
    {
        var screen = Screen.FromRectangle(anchor);
        var wa = screen.WorkingArea;

        var x = anchor.Left + anchor.Width / 2 - Width / 2;
        x = Math.Clamp(x, wa.Left + 8, Math.Max(wa.Left + 8, wa.Right - Width - 8));

        var y = above ? anchor.Top - Height - 8 : anchor.Bottom + 8;
        if (y < wa.Top) y = anchor.Bottom + 8;
        y=Math.Clamp(y,wa.Top+8,Math.Max(wa.Top+8,wa.Bottom-Height-8));

        Location = new Point(x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(BackColor);
        var hc=SystemInformation.HighContrast;
        var ink=hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.Text,BackColor);
        var muted=hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.TextMuted,BackColor);
        using (var border = new Pen(hc?SystemColors.WindowText:Theme.Border))
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

        if (item is null) return;

        if (!imageRect.IsEmpty)
        {
            if (image is not null) DrawCover(g, image, imageRect);
            else
            {
                using var placeholder = new SolidBrush(Theme.Background);
                g.FillRectangle(placeholder, imageRect);
            }
        }

        var rtl=Loc.IsRtl?TextFormatFlags.RightToLeft|TextFormatFlags.Right:TextFormatFlags.Left;
        TextRenderer.DrawText(g,meta,metaFont,metaRect,hc?ink:GalleryColorContrast.Readable(Theme.Accent,BackColor),LineFlags|rtl);
        TextRenderer.DrawText(g,item.Title,titleFont,titleRect,ink,WrapFlags|rtl|TextFormatFlags.EndEllipsis);
        if(!bodyRect.IsEmpty&&bodyRect.Height>0)
            TextRenderer.DrawText(g,body,bodyFont,bodyRect,muted,WrapFlags|rtl|TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g,Loc.T("pv.click"),metaFont,hintRect,muted,LineFlags|rtl);
    }

    private static void DrawCover(Graphics g, Bitmap img, Rectangle dest)
    {
        // Fill the area and crop the overflow from the centre, like CSS "object-fit: cover".
        var srcAspect = (double)img.Width / img.Height;
        var dstAspect = (double)dest.Width / dest.Height;
        Rectangle src;
        if (srcAspect > dstAspect)
        {
            var w = (int)(img.Height * dstAspect);
            src = new Rectangle((img.Width - w) / 2, 0, w, img.Height);
        }
        else
        {
            var h = (int)(img.Width / dstAspect);
            src = new Rectangle(0, (img.Height - h) / 2, img.Width, h);
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(img, dest, src, GraphicsUnit.Pixel);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelImageLoad();
            image?.Dispose();image=null;
            metaFont.Dispose();
            titleFont.Dispose();
            bodyFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
