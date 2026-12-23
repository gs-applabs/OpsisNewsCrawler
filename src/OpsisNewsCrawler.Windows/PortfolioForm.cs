using System.Globalization;
using OpsisNewsCrawler.Core;

namespace OpsisNewsCrawler.Windows;

/// <summary>
/// The portfolio window: what the user owns (quantity, average price), with live prices, value and profit/loss in euro, the change today
/// and two simple indicators (RSI, SMA crossing) computed from the closing prices the program has stored. The idea comes from the terminal
/// dashboard of stonks-cli (MIT), rebuilt here as a window. Not investment advice.
/// </summary>
internal sealed class PortfolioForm : Form
{
    private readonly TickerHost host;
    private readonly DataGridView grid = new();
    private readonly Label summary = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label pnlSummary = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label daySummary = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Font summaryFont = new("Segoe UI Semibold", 12f);
    private readonly Label hint = new() { AutoSize = true, Tag = "muted", MaximumSize = new Size(960, 0), Padding = new Padding(2, 4, 0, 4) };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 20000 };
    private readonly UiRequestSlot ratesRequest = new();
    private bool released;

    public PortfolioForm(TickerHost host)
    {
        this.host = host;
        Text = Loc.T("app.name") + " — " + Loc.T("portfolio.title");
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 560);
        MinimumSize = new Size(820, 380);
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        RightToLeft = Loc.IsRtl ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = Loc.IsRtl;

        var add = new FlatButton { Text = Loc.T("btn.addPosition") };
        var edit = new FlatButton { Text = Loc.T("btn.editPosition") };
        var remove = new FlatButton { Text = Loc.T("btn.removePosition") };
        var refresh = new FlatButton { Text = Loc.T("tray.refresh") };
        var migrate = new FlatButton { Text = Loc.T("settingsR5.migrate") };
        add.SetPrimary(true);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 10, 10, 4), WrapContents = true };
        bar.Controls.AddRange(new Control[] { add, edit, remove, refresh, migrate });

        var summaryHost = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = Math.Max(76,Font.Height*4+10),
            Padding = new Padding(10,4,10,6), ColumnCount=3, RowCount=1, AccessibleName=Loc.T("portfolio.title") };
        for(int i=0;i<3;i++) summaryHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        summaryHost.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var metrics=new[]{(Loc.T("col.value"),summary),(Loc.T("col.pnl"),pnlSummary),(Loc.T("col.day"),daySummary)};
        for(int i=0;i<metrics.Length;i++)
        {
            var (caption,value)=metrics[i];
            var tile=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(3),Padding=new Padding(9,3,9,3),
                BackColor=SystemInformation.HighContrast?SystemColors.Window:Theme.Surface};
            tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            tile.RowStyles.Add(new RowStyle(SizeType.Percent,38));tile.RowStyles.Add(new RowStyle(SizeType.Percent,62));
            var label=new Label{Dock=DockStyle.Fill,Text=caption,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,
                ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:Theme.TextMuted};
            value.Font=summaryFont;value.AutoEllipsis=true;value.UseMnemonic=false;value.BackColor=tile.BackColor;value.AccessibleName=caption;
            tile.Controls.Add(label,0,0);tile.Controls.Add(value,0,1);summaryHost.Controls.Add(tile,i,0);
        }
        DpiChanged+=(_,_)=>summaryHost.Height=Math.Max(76*DeviceDpi/96,Font.Height*4+10);

        ConfigureGrid();
        hint.Text = Loc.T("portfolio.empty");
        var top = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 0, 10, 0) };
        top.Controls.Add(hint);

        Controls.Add(grid);
        Controls.Add(summaryHost);
        Controls.Add(top);
        Controls.Add(bar);
        grid.BringToFront();

        add.Click += (_, _) => EditPosition(null);
        edit.Click += (_, _) => EditSelected();
        remove.Click += (_, _) => RemoveSelected();
        refresh.Click += (_, _) => host.RefreshPortfolio();
        migrate.Click += (_, _) => MigrateSelected();
        void UpdateActions()
        {
            var valid=SelectedPosition() is not null;
            edit.Enabled=remove.Enabled=migrate.Enabled=valid;
        }
        grid.SelectionChanged += (_, _) => UpdateActions();
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };
        grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled=true; } };
        UpdateActions();
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        host.QuotesUpdated += OnQuotes;
        timer.Tick += (_, _) => host.RefreshPortfolio();
        timer.Start();
        FormClosed += (_, _) => ReleasePortfolio();
        HandleCreated += (_, _) => Theme.ApplyTitleBar(this);
        Theme.Apply(this);
        host.SetPortfolioOpen(true);
        _ = ShowAsync();
    }

    private void ReleasePortfolio()
    {
        if (released) return;
        released = true;
        ratesRequest.Cancel();
        timer.Stop();
        timer.Dispose();
        host.QuotesUpdated -= OnQuotes;
        host.SetPortfolioOpen(false);
    }

    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ScrollBars = ScrollBars.Both;
        grid.AccessibleName = Loc.T("portfolio.title");
        grid.BackgroundColor = Theme.Background;
        grid.GridColor = Theme.Border;
        grid.ColumnHeadersHeight = 36;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.RowTemplate.Height = 30;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Surface, ForeColor = Theme.TextMuted, SelectionBackColor = Theme.Surface, SelectionForeColor = Theme.TextMuted,
            Font = new Font("Segoe UI Semibold", 9f), Alignment = DataGridViewContentAlignment.MiddleRight, Padding = new Padding(6, 0, 6, 0)
        };
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Background, ForeColor = Theme.Text, SelectionBackColor = FlatDraw.SurfaceHover, SelectionForeColor = Theme.Text,
            Alignment = DataGridViewContentAlignment.MiddleRight, Padding = new Padding(6, 0, 6, 0)
        };
        void Col(string name, string header, int width, bool left = false)
        {
            var c = new DataGridViewTextBoxColumn { Name = name, HeaderText = header, Width = width, SortMode = DataGridViewColumnSortMode.NotSortable };
            if (left) { c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft; c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft; }
            grid.Columns.Add(c);
        }
        Col("symbol", Loc.T("col.symbol"), 80, left: true);
        Col("name", Loc.T("col.name"), 150, left: true);
        grid.Columns["symbol"]!.Frozen = true;
        grid.Columns["name"]!.MinimumWidth = 120;
        grid.Columns["name"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        Col("qty", Loc.T("col.qty"), 95);
        Col("avg", Loc.T("col.avg"), 135);
        Col("price", Loc.T("col.price"), 90);
        Col("day", Loc.T("col.day"), 85);
        Col("value", Loc.T("col.value"), 110);
        Col("pnl", Loc.T("col.pnl"), 150);
        Col("pnlpct", Loc.T("col.pnlpct"), 85);
        Col("rsi", Loc.T("col.rsi"), 55);
        Col("signal", Loc.T("col.signal"), 100);
        Col("reportedAt", Loc.T("widget.reportedTime"), 160);
    }

    private void OnQuotes()
    {
        if (IsDisposed || Disposing || released) return;
        if (InvokeRequired) BeginInvoke(new Action(() => _ = ShowAsync()));
        else _ = ShowAsync();
    }

    private static readonly CultureInfo Gr = CultureInfo.GetCultureInfo("el-GR");
    private static string Money(decimal v) => v.ToString("#,##0.00", Gr);
    private static string Signed(decimal v) => (v > 0 ? "+" : "") + v.ToString("#,##0.00", Gr);

    private async Task ShowAsync()
    {
        if (ratesRequest.Busy || IsDisposed || Disposing || released) return;
        using var lease = ratesRequest.Start();
        try
        {
            var rates = await host.Ecb.GetAsync(lease.Token);
            if (!ratesRequest.IsCurrent(lease) || IsDisposed || Disposing || released) return;
            var positions = host.Config.Portfolio;
            var overlaps = positions.Count(p => PortfolioLedger.HasTransactions(p,host.Config.PortfolioTransactions));
            var result = PortfolioCalc.Compute(positions, host.QuoteService.LatestByKey, rates, p => host.QuoteService.Store.History(p.StoreKey));
            var greek = Loc.IsGreek;
            var selected = SelectedPosition();
            grid.Rows.Clear();
            foreach (var row in result.Rows)
            {
                var p = row.Position;
                var i = grid.Rows.Add(p.Symbol, p.DisplayName(greek), p.Quantity.ToString("0.####", Gr), Money(p.AvgCost) + " " + p.Currency,
                    row.Price is { } price ? Money(price) : "…",
                    row.ChangePercent is { } c ? (c > 0 ? "+" : "") + c.ToString("0.00", Gr) + " %" : "",
                    row.Value is { } v ? Money(v) : "…",
                    row.Pnl is { } pnl ? Signed(pnl) : "",
                    row.PnlPercent is { } pp ? (pp > 0 ? "+" : "") + pp.ToString("0.00", Gr) + " %" : "",
                    row.Rsi is { } rsi ? rsi.ToString("0", Gr) : "",
                    row.Signal, row.AsOf is { } reported ? reported.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "—");
                grid.Rows[i].Tag=p;
                grid.Rows[i].Cells["price"].ToolTipText=row.AsOf is { } at
                    ? $"{at.ToLocalTime():dd/MM/yyyy HH:mm} · "+(row.Delayed?Loc.T("intelDetail.delayed"):Loc.T("widget.reportedTime"))
                    : Loc.T("analyticsR5.noPrice");
                var up = SystemInformation.HighContrast ? SystemColors.WindowText : GalleryColorContrast.Readable(Color.FromArgb(46, 190, 100), grid.DefaultCellStyle.BackColor);
                var down = SystemInformation.HighContrast ? SystemColors.WindowText : GalleryColorContrast.Readable(Color.FromArgb(235, 80, 80), grid.DefaultCellStyle.BackColor);
                foreach (var name in new[] { "day", "pnl", "pnlpct" })
                {
                    var positive = name == "day" ? row.ChangePercent : row.Pnl;
                    if (positive is { } x && x != 0) grid.Rows[i].Cells[name].Style.ForeColor = x > 0 ? up : down;
                }
                if (row.Signal.StartsWith("▲")) grid.Rows[i].Cells["signal"].Style.ForeColor = up;
                else if (row.Signal.StartsWith("▼")) grid.Rows[i].Cells["signal"].Style.ForeColor = down;
            }
            grid.ClearSelection();
            grid.CurrentCell=null;
            foreach(DataGridViewRow row in grid.Rows)
                if(ReferenceEquals(row.Tag,selected) && selected is not null)
                {grid.CurrentCell=row.Cells[0];row.Selected=true;break;}
            if(grid.Rows.Count>0 && selected is null && grid.Rows[0].Tag is PortfolioPosition)
            {grid.CurrentCell=grid.Rows[0].Cells[0];grid.Rows[0].Selected=true;}
            hint.Visible = positions.Count == 0 || !result.Complete || overlaps > 0;
            hint.Text = overlaps > 0 ? (Loc.T("settingsR5.overlap")) : positions.Count == 0 ? Loc.T("portfolio.empty") : Loc.T("portfolio.incomplete");
            var complete=positions.Count>0&&result.Complete&&overlaps==0;
            // Do not make a partial valuation look like a complete account total.
            summary.Text=complete?Money(result.Value)+" €":"—";
            pnlSummary.Text=complete?Signed(result.Pnl)+" € · "+result.PnlPercent.ToString("0.00",Gr)+"%":"—";
            daySummary.Text=complete?Signed(result.DayChange)+" €":"—";
            var hc=SystemInformation.HighContrast;
            summary.ForeColor=hc?SystemColors.WindowText:GalleryColorContrast.Readable(Theme.Text,summary.BackColor);
            Color Signal(decimal value,Color back)=>hc?SystemColors.WindowText:GalleryColorContrast.Readable(
                !complete||value==0?Theme.Text:value>0?Color.FromArgb(46,190,100):Color.FromArgb(235,80,80),back);
            pnlSummary.ForeColor=Signal(result.Pnl,pnlSummary.BackColor);
            daySummary.ForeColor=Signal(result.DayChange,daySummary.BackColor);
            summary.AccessibleDescription=complete?Loc.T("portfolio.summary",summary.Text,Signed(result.Pnl)+" €",result.PnlPercent.ToString("0.00",Gr),daySummary.Text):hint.Text;
        }
        catch (OperationCanceledException) when (lease.IsCancellationRequested) { }
        finally { ratesRequest.Complete(lease); }
    }

    internal static int PositionIndex(IReadOnlyList<PortfolioPosition> positions, PortfolioPosition? selected)
    {
        if(selected is null)return -1;
        for(var i=0;i<positions.Count;i++)if(ReferenceEquals(positions[i],selected))return i;
        return -1;
    }

    private PortfolioPosition? SelectedPosition()
    {
        var selected=grid.CurrentRow?.Tag as PortfolioPosition;
        return PositionIndex(host.Config.Portfolio,selected)>=0?selected:null;
    }

    private void MigrateSelected()
    {
        var position=SelectedPosition();
        var index=PositionIndex(host.Config.Portfolio,position);
        if(position is null || index<0)return;
        var entries=host.Config.PortfolioTransactions;
        if(PortfolioLedger.HasTransactions(position,entries))
        {
            MessageBox.Show(this,Loc.T("settingsR5.ledgerOverlap"),Text);
            return;
        }
        if(MessageBox.Show(this,Loc.T("settingsR5.migrateConfirm"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        index=PositionIndex(host.Config.Portfolio,position);
        if(index<0 || PortfolioLedger.HasTransactions(position,entries))return;
        try
        {
            var opening=PortfolioLedger.OpeningBalance(position,DateTimeOffset.Now);
            PortfolioLedger.Calculate(new[]{opening});
            entries.Add(opening);
            host.Config.Portfolio.RemoveAt(index);
            if(!host.TrySaveConfig())
            {
                host.Config.Portfolio.Insert(index,position);entries.Remove(opening);
                MessageBox.Show(this,Loc.T("settingsR5.migrateFailed"),Text);
                return;
            }
            _=ShowAsync();
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or OverflowException or IOException or UnauthorizedAccessException)
        {MessageBox.Show(this,ex.Message,Text);}
    }

    private void EditSelected()
    {
        if(SelectedPosition() is { } position)EditPosition(position);
    }

    private void RemoveSelected()
    {
        var selected=SelectedPosition();
        if(selected is null)return;
        if(MessageBox.Show(this,Loc.T("settingsR5.removeHolding", selected.Symbol),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        var index=PositionIndex(host.Config.Portfolio,selected);
        if(index<0)return;
        host.Config.Portfolio.RemoveAt(index);
        if(!host.TrySaveConfig())
        {
            host.Config.Portfolio.Insert(index,selected);
            MessageBox.Show(this,Loc.T("settingsR5.saveFailed"),Text);
            return;
        }
        _ = ShowAsync();
    }

    private void EditPosition(PortfolioPosition? existing)
    {
        using var dialog = new PositionDialog(host, existing);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is not { } result) return;
        var list = host.Config.Portfolio;
        var at = PositionIndex(list,existing);
        if(existing is not null && at<0)return;
        if (at >= 0) list[at] = result;
        else list.Add(result);
        if(!host.TrySaveConfig())
        {
            if(at>=0)list[at]=existing!;
            else list.Remove(result);
            MessageBox.Show(this,Loc.T("settingsR5.saveFailed"),Text);
            return;
        }
        host.RefreshPortfolio();
        _ = ShowAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleasePortfolio();
        base.Dispose(disposing);
        if (disposing) summaryFont.Dispose();
    }
}

/// <summary>Add or change one position: choose the instrument (search), the quantity, the average price paid and its currency.</summary>
internal sealed class PositionDialog : Form
{
    private readonly FlatText search = new();
    private readonly FlatList list = new();
    private readonly FlatText quantity = new();
    private readonly FlatText avgCost = new();
    private readonly FlatComboBox currency = new();
    private readonly List<QuoteInstrument> all;
    private List<QuoteInstrument> shown = new();

    public PortfolioPosition? Result { get; private set; }

    public PositionDialog(TickerHost host, PortfolioPosition? existing)
    {
        Text = Loc.T("dlg.position");
        Icon = AppIcon.Get();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 520);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;

        // Every instrument the program knows: the watch list plus the downloaded lists of the Euronext markets.
        all = host.Config.Watchlist.Concat(EuronextCatalog.Markets.SelectMany(m => EuronextCatalog.LoadCached(m.Mic)))
            .Where(i => i.Source != QuoteSource.Currency)
            .GroupBy(i => $"{i.Source}|{i.Market}|{i.Code}").Select(g => g.First())
            .OrderBy(i => i.Symbol, StringComparer.OrdinalIgnoreCase).ToList();

        var y = 14;
        Label Caption(string text, int top) => new() { Text = text, Left = 16, Top = top, AutoSize = true, Tag = "muted" };
        Controls.Add(Caption(Loc.T("lbl.instrument"), y));
        search.SetBounds(16, y + 22, 528, 32);
        list.SetBounds(16, y + 62, 528, 250);
        list.SetShowChecks(false);
        Controls.Add(search);
        Controls.Add(list);
        y += 326;
        Controls.Add(Caption(Loc.T("lbl.quantity"), y));
        Controls.Add(Caption(Loc.T("lbl.avgCost"), y));
        Controls[^1].Left = 200;
        Controls.Add(Caption(Loc.T("lbl.currency"), y));
        Controls[^1].Left = 400;
        quantity.SetBounds(16, y + 22, 170, 32);
        avgCost.SetBounds(200, y + 22, 186, 32);
        currency.SetBounds(400, y + 22, 144, 32);
        currency.SetItems(new[] { "EUR", "USD", "GBP", "CHF", "JPY", "NOK" }, 0);
        Controls.Add(quantity);
        Controls.Add(avgCost);
        Controls.Add(currency);
        var ok = new FlatButton { Text = Loc.T("btn.ok"), Left = 16, Top = 470 };
        ok.SetPrimary(true);
        var cancel = new FlatButton { Text = Loc.T("btn.cancel"), Left = 110, Top = 470, DialogResult = DialogResult.Cancel };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        search.TextValueChanged += (_, _) => Fill();
        Fill();
        if (existing is not null)
        {
            search.Value = existing.Symbol;
            Fill();
            if (shown.Count > 0) list.SetChecked(0, true);
            quantity.Value = existing.Quantity.ToString("0.####", CultureInfo.CurrentCulture);
            avgCost.Value = existing.AvgCost.ToString("0.####", CultureInfo.CurrentCulture);
            var idx = Array.IndexOf(new[] { "EUR", "USD", "GBP", "CHF", "JPY", "NOK" }, existing.Currency);
            currency.SelectSilently(Math.Max(0, idx));
        }
        list.ItemChecked += (index, isChecked) =>
        {
            if (!isChecked) return;
            for (var i = 0; i < shown.Count; i++) if (i != index) list.SetChecked(i, false); // one choice only
            if (index >= 0 && index < shown.Count) currency.SelectSilently(CurrencyIndexFor(shown[index]));
        };
        ok.Click += (_, _) => Accept(existing);
        Theme.Apply(this);
        HandleCreated += (_, _) => Theme.ApplyTitleBar(this);
    }

    private static int CurrencyIndexFor(QuoteInstrument i) => i.Unit.StartsWith("$") ? 1 : 0;

    private void Fill()
    {
        var term = search.Value.Trim();
        shown = all.Where(i => term.Length == 0 || i.Symbol.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                               i.NameEn.Contains(term, StringComparison.OrdinalIgnoreCase) || i.NameEl.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Take(200).ToList();
        list.ClearRows();
        foreach (var i in shown) list.AddRow($"{i.Symbol}  —  {i.DisplayName(Loc.IsGreek)}", false);
    }

    private static bool TryNumber(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value > 0;

    private void Accept(PortfolioPosition? existing)
    {
        var chosen = Enumerable.Range(0, shown.Count).Where(i => list.GetChecked(i)).Select(i => shown[i]).FirstOrDefault();
        var instrument = chosen ?? (existing is not null ? existing.ToInstrument() : null);
        if (instrument is null || !TryNumber(quantity.Value, out var q) || !TryNumber(avgCost.Value, out var cost))
        {
            MessageBox.Show(this, Loc.T("msg.badNumber"), Loc.T("app.name"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var code = new[] { "EUR", "USD", "GBP", "CHF", "JPY", "NOK" }[Math.Clamp(currency.SelectedIndex, 0, 5)];
        Result = chosen is null && existing is not null
            ? new PortfolioPosition { Source = existing.Source, Market = existing.Market, Code = existing.Code, Symbol = existing.Symbol, NameEl = existing.NameEl, NameEn = existing.NameEn, Quantity = q, AvgCost = cost, Currency = code }
            : PortfolioPosition.From(instrument, q, cost, code);
        DialogResult = DialogResult.OK;
    }
}
