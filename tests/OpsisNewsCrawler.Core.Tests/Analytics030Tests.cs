using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>0.30.0 analytics: pure measures over existing data; missing data gives no number.</summary>
public sealed class Analytics030Tests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static NewsItem Item(string title, string host, DateTimeOffset at, string? summary = null) =>
        new(title, $"https://{host}/{Math.Abs(title.GetHashCode())}", host, at, summary);

    private static DatedClose[] Closes(params decimal[] values) =>
        values.Select((v, i) => new DatedClose(new DateOnly(2026, 1, 1).AddDays(i), v)).ToArray();

    [Theory]
    [InlineData(401,true)]
    [InlineData(403,true)]
    [InlineData(429,true)]
    [InlineData(404,false)]
    [InlineData(503,false)]
    public void EconomicAccessRefusalIsNotATransientProviderError(int status, bool refused)
    {
        Assert.Equal(refused,EconomicCalendar.IsAccessRefused((System.Net.HttpStatusCode)status));
        Assert.False(EconomicCalendar.IsAccessRefused(null));
    }

    [Fact]
    public void SelectedEntityUsesExistingTopicCatalogWithoutAutomaticAlerts()
    {
        var existing=new List<TopicWatch>{new(){Id="keep-id",Name="Athens",Terms=new(){"Αθήνα"},Enabled=false}};
        Assert.Equal(TopicWatch.EntityAddResult.AlreadyCovered,TopicWatch.PrepareEntityWatch(existing,"ΑΘΗΝΑ",out var duplicate));
        Assert.Null(duplicate);
        Assert.Equal(TopicWatch.EntityAddResult.Added,TopicWatch.PrepareEntityWatch(existing,"European Commission",out var updated));
        Assert.Single(existing);Assert.NotNull(updated);
        Assert.Equal(2,updated!.Count);Assert.Equal("keep-id",updated[0].Id);Assert.False(updated[0].Enabled);
        Assert.NotSame(existing[0],updated[0]);
        Assert.True(updated[1].Enabled);Assert.False(updated[1].Notify);Assert.NotEmpty(updated[1].Id);
        Assert.Equal("European Commission",Assert.Single(updated[1].Terms));
        var full=Enumerable.Range(0,50).Select(i=>new TopicWatch{Name="topic"+i}).ToList();
        Assert.Equal(TopicWatch.EntityAddResult.LimitReached,TopicWatch.PrepareEntityWatch(full,"new topic",out var excess));
        Assert.Null(excess);
        Assert.Equal(TopicWatch.EntityAddResult.InvalidName,TopicWatch.PrepareEntityWatch(existing,"ab",out _));
    }

    [Fact]
    public void IndicatorSeriesKeepsUnitsAndGapsWithoutMixingProviders()
    {
        var id = EconomicCalendar.BlsCpiSeries;
        var january = new EconomicObservation(id, new DateOnly(2026,1,1), 300, "index (1982–84=100)", "");
        var march = january with { Month = new DateOnly(2026,3,1), Value = 302 };
        var rows = EconomicCalendar.ObservationSeries(new[] { march, january, january with { Value=301 },
            march with { Unit="%" }, march with { SeriesId=EconomicCalendar.EurostatInflationSeries, Unit="%" },
            march with { Month=new DateOnly(2026,3,2) } }, id);
        Assert.Equal(new[] {301m,302m}, rows.Select(o=>o.Value));
        Assert.False(EconomicCalendar.AdjacentObservationMonths(rows[0].Month, rows[1].Month));
        Assert.True(EconomicCalendar.AdjacentObservationMonths(new DateOnly(2025,12,1), rows[0].Month));
        Assert.Empty(EconomicCalendar.ObservationSeries(rows, "unknown"));
        Assert.Equal(36, EconomicCalendar.ObservationSeries(Enumerable.Range(0,40).Select(i=>january with {Month=january.Month.AddMonths(-i)}),id).Count);
    }

    [Fact]
    public void SeriesSkipsBadRowsAndKeepsOnePerDay()
    {
        var s = MarketMetrics.Series(new[]
        {
            new Candle("2026-01-02", 1, 1, 1, 11, true), new Candle("2026-01-01", 1, 1, 1, 10, true), new Candle("bad", 1, 1, 1, 9, true),
            new Candle("2026-01-02", 1, 1, 1, 12, true), new Candle("2026-01-03", 1, 1, 1, 0, true)
        });
        Assert.Equal(new[] { 10m, 12m }, s.Select(x => x.Close));
    }

    [Fact]
    public void SeriesAcceptsActualQuoteStoreDatesAndMixedLegacyDates()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "quotes.json");
        try
        {
            var store = new QuoteStore(path);
            store.Record("X", "20261125", 10m);
            store.Record("X", "20261126", 12m);
            store.Save();
            var candles = new QuoteStore(path).Candles("X").Concat(new[] { new Candle("2026-11-26", 12, 12, 12, 12, true) });
            var series = MarketMetrics.Series(candles);
            Assert.Equal(new[] { new DateOnly(2026, 11, 25), new DateOnly(2026, 11, 26) }, series.Select(p => p.Day));
            Assert.Equal(new[] { 10m, 12m }, series.Select(p => p.Close));
            Assert.Equal(0d, MarketMetrics.MaxDrawdown(series)!.Percent);
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(path))) Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void VolatilityNeedsEnoughSamplesAndIsZeroForAFlatSeries()
    {
        Assert.Null(MarketMetrics.AnnualisedVolatility(Closes(10, 11, 12)));
        var flat = Closes(Enumerable.Repeat(10m, 30).ToArray());
        Assert.Equal(0, MarketMetrics.AnnualisedVolatility(flat)!.AnnualisedPercent);
        var jumpy = Closes(Enumerable.Range(0, 30).Select(i => i % 2 == 0 ? 10m : 11m).ToArray());
        Assert.True(MarketMetrics.AnnualisedVolatility(jumpy)!.AnnualisedPercent > 50);
    }

    [Fact]
    public void DrawdownIsPeakToLaterTrough()
    {
        var d = MarketMetrics.MaxDrawdown(Closes(10, 20, 15, 25, 10, 30))!;
        Assert.Equal(60, d.Percent);                                  // 25 -> 10
        Assert.Equal(new DateOnly(2026, 1, 4), d.Peak);
        Assert.Equal(new DateOnly(2026, 1, 5), d.Trough);
        Assert.Equal(0, MarketMetrics.MaxDrawdown(Closes(1, 2, 3))!.Percent);
        Assert.Null(MarketMetrics.MaxDrawdown(Closes(5)));
    }

    [Fact]
    public void DrawdownPathUsesObservedDatesAndTheSamePeakAsSummary()
    {
        var input=new[]{new DatedClose(new DateOnly(2026,1,2),100),new DatedClose(new DateOnly(2026,1,5),120),
            new DatedClose(new DateOnly(2026,1,9),90),new DatedClose(new DateOnly(2026,1,12),120),new DatedClose(new DateOnly(2026,1,14),130)};
        var path=MarketMetrics.DrawdownPath(input);
        Assert.Equal(input.Select(x=>x.Day),path.Select(x=>x.Day));
        Assert.Equal(new[]{0d,0d,25d,0d,0d},path.Select(x=>x.LossPercent));
        Assert.Equal(input[1].Day,path[2].Peak);
        Assert.Equal(25d,MarketMetrics.MaxDrawdown(input)!.Percent);
        Assert.Equal(input[2].Day,MarketMetrics.MaxDrawdown(input)!.Trough);
        Assert.Empty(MarketMetrics.DrawdownPath(input.Reverse().ToArray()));
        Assert.Empty(MarketMetrics.DrawdownPath(new[]{input[0],input[0]}));
        Assert.Empty(MarketMetrics.DrawdownPath(new[]{input[0],input[1] with {Close=0}}));
    }

    [Fact]
    public void ComparisonUsesOnlyCommonDays()
    {
        var a = Closes(100, 110, 121);
        var b = new[] { new DatedClose(new DateOnly(2026, 1, 1), 200), new DatedClose(new DateOnly(2026, 1, 3), 210) };
        var c = MarketMetrics.Compare(a, b)!;
        Assert.Equal(21, c.SeriesPercent);
        Assert.Equal(5, c.BenchmarkPercent);
        Assert.Equal(2, c.CommonDays);
        Assert.Null(MarketMetrics.Compare(a, new[] { new DatedClose(new DateOnly(2030, 1, 1), 1) }));
    }

    [Fact]
    public void AllocationNeverMixesCurrenciesAndCountsUnvalued()
    {
        var r = MarketMetrics.Allocation(new (string, string, decimal?)[] { ("A", "EUR", 30), ("B", "eur", 70), ("C", "USD", 5), ("D", "EUR", null) });
        Assert.Equal(1, r.Unvalued);
        Assert.Equal(3, r.Valued);
        Assert.Equal(70, r.Rows.Single(x => x.Name == "B").PercentOfCurrency);
        Assert.Equal(100, r.Rows.Single(x => x.Name == "C").PercentOfCurrency);
    }

    [Fact]
    public void TimeWeightedReturnRemovesTheEffectOfMoneyMovedIn()
    {
        // +10 %, then a deposit of 100 and +10 % again: 21 % whatever the deposit
        var points = new[]
        {
            new ValuationPoint(new DateOnly(2026, 1, 1), 100),
            new ValuationPoint(new DateOnly(2026, 2, 1), 210, 100),
            new ValuationPoint(new DateOnly(2026, 3, 1), 231)
        };
        Assert.Equal(21, MarketMetrics.TimeWeightedReturnPercent(points));
        Assert.Null(MarketMetrics.TimeWeightedReturnPercent(points.Take(1).ToArray()));
        Assert.Null(MarketMetrics.TimeWeightedReturnPercent(new[] { points[1], points[0] }));                        // wrong order
        Assert.Null(MarketMetrics.TimeWeightedReturnPercent(new[] { new ValuationPoint(new DateOnly(2026, 1, 1), 0), points[2] }));
    }

    private static NewsItem[] Sample() => new[]
    {
        Item("European Commission proposes new budget for Angela Merkel Foundation", "a.example", Now.AddHours(-1)),
        Item("Angela Merkel Foundation welcomes European Commission plan", "b.example", Now.AddHours(-3)),
        Item("European Commission delays the vote", "c.example", Now.AddHours(-5)),
        Item("Earthquake in Japan, no damage", "c.example", Now.AddHours(-2)),
        Item("Japan markets rise", "d.example", Now.AddHours(-30))
    };

    [Fact]
    public void EntitiesAndRelationsKeepTheirEvidence()
    {
        var entities = NewsAnalytics.Entities(Sample());
        var commission = entities.Single(e => e.Name == "European Commission");
        Assert.Equal(3, commission.Reports);
        Assert.Equal(3, commission.Links.Count);
        var link = Assert.Single(NewsAnalytics.Relations(Sample()));
        Assert.Equal(2, link.Reports);
        Assert.Contains("European Commission", new[] { link.A, link.B });
    }

    [Fact]
    public void AnalyticsCountsUniqueReportIdentitiesAndKeepsCaseSensitiveEvidenceLinks()
    {
        var a = new NewsItem("European Commission visits Japan", "https://example.org/A", "Example", Now.AddMinutes(-5));
        var b = new NewsItem("European Commission visits Japan", "https://example.org/a", "Example", Now.AddMinutes(-10));
        var duplicate = a with { Url = a.Url + "#section" };
        var news = new[] { a, duplicate, a, b };
        var entity = NewsAnalytics.Entities(news).Single(e => e.Name == "European Commission");
        Assert.Equal(2, entity.Reports);
        Assert.Equal(1, entity.Publishers);
        Assert.Equal(new[] { a.Url, b.Url }, entity.Links);
        Assert.Equal(2, NewsAnalytics.Places(news).Single(p => p.CountryCode == "JP").Reports);
        Assert.Equal(2, NewsAnalytics.Trend(news, "Japan", Now).Sum(t => t.Reports));
        Assert.Equal(2, NewsAnalytics.NearMove(news, "Japan", Now).Count);
        Assert.Empty(NewsAnalytics.NearMove(news, "a b", Now));
        Assert.Empty(NewsAnalytics.NearMove(news, " , ; ", Now));
        Assert.Empty(NewsAnalytics.Entities(new[] { a, duplicate, a }));
    }

    [Fact]
    public void NearMoveDeduplicatesBeforeDisplayLimit()
    {
        var first = new NewsItem("Japan markets", "https://example.org/first", "Example", Now);
        var other = first with { Url = "https://example.org/other", PublishedAt = Now.AddMinutes(-1) };
        var rows = Enumerable.Repeat(first, 350).Append(other);
        Assert.Equal(2, NewsAnalytics.NearMove(rows, "Japan", Now).Count);
    }

    [Fact]
    public void NearMoveInstrumentFilterCannotAttachUnrelatedHeadlinesToEveryQuote()
    {
        var gold=new QuoteInstrument(QuoteSource.Metals,"XAU","XAU","Χρυσός","Gold","$/oz");
        var silver=new QuoteInstrument(QuoteSource.Metals,"XAG","XAG","Άργυρος","Silver","$/oz");
        var a=Item("Gold prices rise","a.example",Now);
        var b=Item("Χρυσός σε άνοδο","b.example",Now.AddHours(-1));
        var c=Item("Silver prices rise","c.example",Now);
        var d=Item("Goldsmith exhibition","d.example",Now);
        var e=Item("XAU reference","e.example",Now.AddHours(25));
        var rows=new[]{a,b,c,d,e,a with{Url=a.Url+"#copy"}};
        Assert.True(NewsAnalytics.MatchesMoveInstrument(gold,"χρυσος"));
        Assert.False(NewsAnalytics.MatchesMoveInstrument(silver,"gold"));
        Assert.Equal(new[]{a,b},NewsAnalytics.NearMoveForInstrument(rows,gold,Now));
        Assert.Equal(c,Assert.Single(NewsAnalytics.NearMoveForInstrument(rows,silver,Now)));
    }

    [Fact]
    public void NearMoveRejectsStaleFutureAndFuturesReferenceObservations()
    {
        var instrument=new QuoteInstrument(QuoteSource.Metals,"TEST","T","Test","Test","USD");
        var quote=new MarketQuote("T","Test",100m,3m,Now,Delayed:false);
        Assert.True(NewsAnalytics.IsNearMoveObservation(instrument,quote,Now));
        Assert.False(NewsAnalytics.IsNearMoveObservation(instrument,quote with{AsOf=Now.AddMinutes(1)},Now));
        Assert.False(NewsAnalytics.IsNearMoveObservation(instrument,quote with{AsOf=Now.AddDays(-30)},Now));
        Assert.False(NewsAnalytics.IsNearMoveObservation(instrument,quote with{Basis=MarketPriceBasis.FuturesReference},Now));
        Assert.False(NewsAnalytics.IsNearMoveObservation(instrument,quote with{ChangePercent=2m},Now));
    }

    [Fact]
    public void TrendCoveragePlacesAndNearMove()
    {
        var trend = NewsAnalytics.Trend(Sample(), "japan", Now, buckets: 4, hoursPerBucket: 12);
        Assert.Equal(4, trend.Count);
        Assert.Equal(1, trend[^1].Reports);
        Assert.Equal(2, trend.Sum(t => t.Reports));
        Assert.All(NewsAnalytics.Trend(Sample(), "  ", Now), t => Assert.Equal(0, t.Reports));
        Assert.NotEmpty(NewsAnalytics.Coverage(Sample()));
        var japan = NewsAnalytics.Places(Sample()).Single(p => p.CountryCode == "JP");
        Assert.Equal(2, japan.Reports);
        Assert.Single(NewsAnalytics.NearMove(Sample(), "Japan", Now, TimeSpan.FromHours(6)));
        Assert.Empty(NewsAnalytics.NearMove(Sample(), "x", Now));
    }

    [Fact]
    public void TrendCountsAllBoundedMatchesRatherThanDisplayLimit()
    {
        var items = Enumerable.Range(0, 420).Select(i => Item("Αθήνα " + i, "a.example", Now.AddMinutes(-i % 60 - 1))).ToArray();
        Assert.Equal(300, NewsSearch.Find(items, new NewsQuery("αθηνα")).Count);
        Assert.Equal(420, NewsAnalytics.Trend(items, "αθηνα", Now).Sum(b => b.Reports));
        Assert.All(NewsAnalytics.Trend(items, "x", Now), b => Assert.Equal(0, b.Reports));
        Assert.Equal(0, NewsAnalytics.Trend(items, "missing", Now).Sum(b => b.Reports));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BlsObservationsUseKnownSeriesAndReferenceMonth(bool arrayResults)
    {
        const string group = """{"series":[{"seriesID":"CUUR0000SA0","data":[{"year":"2026","period":"M10","value":"320.125","footnotes":[{"text":"Preliminary"}]},{"year":"2026","period":"M13","value":"999"},{"year":"2026","period":"M09","value":"-"}]},{"seriesID":"LNS14000000","data":[{"year":"2026","period":"M10","value":"4.2"},{"year":"2026","period":"M09","value":"101"}]},{"seriesID":"UNKNOWN","data":[{"year":"2026","period":"M10","value":"1"}]}]}""";
        var json = "{\"status\":\"REQUEST_SUCCEEDED\",\"Results\":" + (arrayResults ? "[" + group + "]" : group) + "}";
        var handler = new CalendarFixtureHandler(json);
        var rows = await EconomicCalendar.FetchBlsObservationsAsync(handler: handler);
        Assert.Equal(EconomicCalendar.BlsDataUrl, handler.RequestUrl);
        Assert.Equal(2, rows.Count);
        var cpi = rows.Single(x => x.SeriesId == EconomicCalendar.BlsCpiSeries);
        Assert.Equal(new DateOnly(2026, 10, 1), cpi.Month);
        Assert.Equal(320.125m, cpi.Value);
        Assert.Equal("Preliminary", cpi.Footnote);
        Assert.Equal("%", rows.Single(x => x.SeriesId == EconomicCalendar.BlsUnemploymentSeries).Unit);
        await Assert.ThrowsAsync<InvalidDataException>(() => EconomicCalendar.FetchBlsObservationsAsync(handler: new CalendarFixtureHandler("{\"status\":\"REQUEST_NOT_PROCESSED\"}")));
    }

    [Fact]
    public async Task BlsRejectsConflictingObservationsAndCollapsesExactDuplicates()
    {
        const string fixture="""{"status":"REQUEST_SUCCEEDED","Results":{"series":[{"seriesID":"CUUR0000SA0","data":[{"year":"2026","period":"M10","value":"320"},{"year":"2026","period":"M10","value":"320"}]},{"seriesID":"LNS14000000","data":[{"year":"2026","period":"M10","value":"4.2"}]}]}}""";
        var rows=await EconomicCalendar.FetchBlsObservationsAsync(handler:new CalendarFixtureHandler(fixture));
        Assert.Equal(2,rows.Count);
        var index=fixture.LastIndexOf("320",StringComparison.Ordinal);
        var conflicting=fixture[..index]+"321"+fixture[(index+3)..];
        await Assert.ThrowsAsync<InvalidDataException>(()=>EconomicCalendar.FetchBlsObservationsAsync(handler:new CalendarFixtureHandler(conflicting)));
    }

    [Fact]
    public async Task EurostatObservationsValidateDimensionsAndSparseCells()
    {
        const string inflation = """{"id":["freq","unit","coicop18","geo","time"],"size":[1,1,1,1,3],"dimension":{"freq":{"category":{"index":{"M":0}}},"unit":{"category":{"index":{"RCH_A":0}}},"coicop18":{"category":{"index":{"TOTAL":0}}},"geo":{"category":{"index":{"EU27_2020":0}}},"time":{"category":{"index":{"2026-10":2,"2026-08":0,"2026-09":1}}}},"value":{"2":2.4,"0":-0.1},"status":{"2":"p"}}""";
        const string unemployment = """{"id":["time","geo","unit","freq","s_adj","age","sex"],"size":[3,1,1,1,1,1,1],"dimension":{"time":{"category":{"index":{"2026-08":0,"2026-09":1,"2026-10":2}}},"geo":{"category":{"index":{"EU27_2020":0}}},"unit":{"category":{"index":{"PC_ACT":0}}},"freq":{"category":{"index":{"M":0}}},"s_adj":{"category":{"index":{"SA":0}}},"age":{"category":{"index":{"TOTAL":0}}},"sex":{"category":{"index":{"T":0}}}},"value":[6.1,null,6.2]}""";
        var handler = new EurostatFixtureHandler(inflation, unemployment);
        var rows = await EconomicCalendar.FetchEurostatObservationsAsync(handler: handler);
        Assert.Equal(4, rows.Count);
        Assert.Equal(2, handler.Requests);
        var latest = rows.First();
        Assert.Equal(new DateOnly(2026, 10, 1), latest.Month);
        Assert.Equal(2.4m, latest.Value);
        Assert.Equal("p", latest.Footnote);
        Assert.Contains(rows, o => o.Value == -0.1m);
        Assert.All(rows, o => Assert.Contains("ec.europa.eu", o.SourceUrl));
        await Assert.ThrowsAsync<InvalidDataException>(() => EconomicCalendar.FetchEurostatObservationsAsync(handler:
            new EurostatFixtureHandler(inflation.Replace("EU27_2020", "US"), unemployment)));
    }

    [Theory]
    [InlineData("bls")]
    [InlineData("eurostat")]
    [InlineData("schedule")]
    [InlineData("dividends")]
    public async Task EconomicResponsesRejectOversizedBodiesBeforeParsing(string provider)
    {
        var handler = new CalendarFixtureHandler(new string('x', 1_000_001));
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            switch (provider)
            {
                case "bls": await EconomicCalendar.FetchBlsObservationsAsync(handler: handler); break;
                case "eurostat": await EconomicCalendar.FetchEurostatObservationsAsync(handler: handler); break;
                case "schedule": await EconomicCalendar.FetchUpdateAsync(false, handler: handler); break;
                default: await EconomicCalendar.FetchFreeDividendsAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1), handler: handler); break;
            }
        });
    }

    [Fact]
    public async Task EurostatCancellationDoesNotStartAnotherRequest()
    {
        using var cts = new CancellationTokenSource();
        var handler = new CancelEurostatHandler(cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => EconomicCalendar.FetchEurostatObservationsAsync(cts.Token, handler));
        Assert.Equal(1, handler.Requests);
    }

    private sealed class CancelEurostatHandler(CancellationTokenSource cts) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            cts.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(ct);
        }
    }

    private sealed class EurostatFixtureHandler(string inflation, string unemployment) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Requests++;
            Assert.Equal(HttpMethod.Get, request.Method);
            var url = request.RequestUri!.AbsoluteUri;
            Assert.Contains(url, new[] { EconomicCalendar.EurostatInflationUrl, EconomicCalendar.EurostatUnemploymentUrl });
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(url == EconomicCalendar.EurostatInflationUrl ? inflation : unemployment)
            });
        }
    }

    [Fact]
    public async Task FreeDividendDuplicatesMustAgreeOnAmountCurrencyAndPaymentDate()
    {
        const string row="""{"symbol":"ABC","amount":1.75,"currency":"USD","pay_date":"2026-12-15","status":"declared"}""";
        var day=new DateOnly(2026,12,1);
        string Payload(string other)=>"{\"ex_date\":\"2026-12-01\",\"count\":2,\"dividends\":["+row+","+other+"]}";
        var rows=await EconomicCalendar.FetchFreeDividendsAsync(day,day,handler:new CalendarFixtureHandler(Payload(row)));
        Assert.Equal(2,rows.Count);
        foreach(var other in new[]{row.Replace("1.75","2.25"),row.Replace("USD","EUR"),row.Replace("12-15","12-16")})
            await Assert.ThrowsAsync<InvalidDataException>(()=>EconomicCalendar.FetchFreeDividendsAsync(day,day,
                handler:new CalendarFixtureHandler(Payload(other))));
    }

    [Fact]
    public async Task FreeDividendsRequireNoCredentialsAndIgnoreEstimates()
    {
        const string json = """{"ex_date":"2026-12-01","count":4,"dividends":[{"symbol":"ABC","amount":1.75,"pay_date":"2026-12-15","status":"declared","special":false},{"symbol":"ABC","amount":0.5,"pay_date":"2026-12-15","status":"declared","special":true},{"symbol":"XYZ","amount":3,"status":"estimated"},{"symbol":"BAD&","amount":2,"status":"declared"}]}""";
        var day = new DateOnly(2026,12,1);
        var handler = new CalendarFixtureHandler(json);
        var rows = await EconomicCalendar.FetchFreeDividendsAsync(day,day,handler:handler);
        Assert.Equal(EconomicCalendar.FreeDividendEndpoint+"2026-12-01",handler.RequestUrl);
        Assert.Equal(4,rows.Count);
        Assert.Equal(4,rows.Select(e=>e.Id).Distinct().Count());
        Assert.All(rows,e=>{Assert.StartsWith("sd-",e.Id);Assert.Equal("SmarterDividends",e.Source);Assert.Equal("https://smarterdividends.com/ex-dividend-dates/2026-12-01",e.Url);Assert.Null(e.Unit);});
        Assert.Equal(rows,EconomicCalendar.Merge(rows,await EconomicCalendar.FetchFreeDividendsAsync(day,day,handler:new CalendarFixtureHandler(json))));
        await Assert.ThrowsAsync<InvalidDataException>(()=>EconomicCalendar.FetchFreeDividendsAsync(day,day,handler:new CalendarFixtureHandler(json.Replace("\"count\":4","\"count\":3"))));
        Assert.Empty(await EconomicCalendar.FetchFreeDividendsAsync(day,day,handler:new CalendarFixtureHandler("""{"ex_date":"2026-12-01","count":0,"dividends":[]}""")));
        await Assert.ThrowsAsync<HttpRequestException>(()=>EconomicCalendar.FetchFreeDividendsAsync(day,day,handler:new CalendarFixtureHandler("{}",System.Net.HttpStatusCode.Forbidden)));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(31)]
    public async Task FreeDividendPublicEntryRejectsOutsideWindowBeforeNetwork(int offset)
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offset < 0 ? -9 : 32);
        using var handler = new CalendarFixtureHandler("{}");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            EconomicCalendar.FetchFreeDividendsAsync(day, handler: handler));
        Assert.Null(handler.RequestUrl);
    }

    [Theory]
    [InlineData(-8,false)]
    [InlineData(-7,true)]
    [InlineData(30,true)]
    [InlineData(31,false)]
    public async Task FreeDividendRequestAdmitsOnlyInclusiveWindow(int offset,bool allowed)
    {
        var today = new DateOnly(2026,12,23);
        var day = today.AddDays(offset);
        var iso = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        using var handler = new CalendarFixtureHandler(
            System.Text.Json.JsonSerializer.Serialize(new { ex_date = iso, count = 0, dividends = Array.Empty<object>() }));
        if (allowed)
        {
            Assert.Empty(await EconomicCalendar.FetchFreeDividendsAsync(day, today, handler: handler));
            Assert.Equal(EconomicCalendar.FreeDividendEndpoint + iso, handler.RequestUrl);
        }
        else
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                EconomicCalendar.FetchFreeDividendsAsync(day, today, handler: handler));
            Assert.Null(handler.RequestUrl);
        }
    }

    [Fact]
    public void ScheduleRefreshPreservesEnrichmentOnlyForUnchangedRelease()
    {
        var schedule = new EconomicEvent("bls-ics-one","CPI","US",Now,"BLS") { Category="macro" };
        var enriched = schedule with { Actual="2.5", Forecast="2.2", Previous="2.8", Unit="%", Period="2026-10", Revised="2.7" };
        EconomicScheduleUpdate Update(EconomicEvent item) => new(new[]{item},new HashSet<string>());
        var preserved = Assert.Single(EconomicCalendar.ApplyUpdate(new[]{enriched},Update(schedule)));
        Assert.Equal(enriched,preserved);
        Assert.Equal(enriched,Assert.Single(EconomicCalendar.ImportJson(EconomicCalendar.ExportJson(new[]{enriched}))));
        var moved = Assert.Single(EconomicCalendar.ApplyUpdate(new[]{enriched},Update(schedule with {StartsAt=Now.AddDays(1)})));
        Assert.Null(moved.Actual);
        Assert.Null(moved.Period);
        Assert.Null(Assert.Single(EconomicCalendar.ApplyUpdate(new[]{enriched},Update(schedule with {Title="Other release"}))).Forecast);
        Assert.Equal("3.1",Assert.Single(EconomicCalendar.ApplyUpdate(new[]{enriched},Update(schedule with {Actual="3.1"}))).Actual);
        var cancelled = new EconomicScheduleUpdate(Array.Empty<EconomicEvent>(),new HashSet<string>{schedule.Id});
        Assert.Empty(EconomicCalendar.ApplyUpdate(new[]{enriched},cancelled));
    }

    [Fact]
    public void CalendarRetentionPreservesNearTermAndRecentHistoryBeforeDistantDates()
    {
        var day = new DateOnly(2026, 12, 1);
        var now = new DateTimeOffset(2026, 12, 1, 23, 30, 0, TimeSpan.FromHours(-5));
        EconomicEvent Entry(string id, int offset)
        {
            var date = day.AddDays(offset);
            return new EconomicEvent(id, id, "GR", new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), "Fixture")
            { ScheduledDate = date };
        }
        var distant = Enumerable.Range(100, 1200).Select(i => Entry("future-" + i, i)).ToArray();
        var near = Entry("today", 0);
        var upcoming = Entry("upcoming", 90);
        var recent = Entry("recent", -90);
        var timed = new EconomicEvent("timed", "Timed", "GR", now.AddMinutes(10), "Fixture");
        var revised = near with { Title = "Updated release" };
        var result = EconomicCalendar.Merge(distant.Concat(new[] { near, upcoming, recent, timed }), new[] { revised }, now);
        Assert.Equal(EconomicCalendar.StoredEventLimit, result.Count);
        Assert.Contains(revised, result);
        Assert.Contains(upcoming, result);
        Assert.Contains(recent, result);
        Assert.Contains(timed, result);
        Assert.DoesNotContain(result, e => e.Id == "future-1299");
        Assert.Equal(result.Select(e=>e.StartsAt).OrderBy(x=>x),result.Select(e=>e.StartsAt));
        Assert.Equal(result,EconomicCalendar.Merge(result,Array.Empty<EconomicEvent>(),now));
        Assert.Equal(result,EconomicCalendar.Merge(distant.Reverse().Concat(new[]{near,upcoming,recent,timed}),new[]{revised},now));
    }

    [Fact]
    public void ClassifiedIcsImportKeepsStableUidAndExplicitProvenance()
    {
        const string ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:issuer-2026\r\nSUMMARY:Company results\r\nDTSTART;VALUE=DATE:20261210\r\nURL:https://example.com/results\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var old = Assert.Single(EconomicCalendar.ImportIcs(ics, allowDateOnly:true));
        var entry = Assert.Single(EconomicCalendar.ImportClassifiedIcs(ics,"Issuer supplied file","GR","results"));
        Assert.Equal(old.Id, entry.Id);
        Assert.Equal("results",entry.Category);
        Assert.Equal("Issuer supplied file",entry.Source);
        Assert.Equal("GR",entry.Country);
        Assert.Equal(new DateOnly(2026,12,10),entry.ScheduledDate);
        Assert.Equal("https://example.com/results",entry.Url);
        Assert.Equal(entry,Assert.Single(EconomicCalendar.Merge(new[]{old},new[]{entry})));
        Assert.Equal("other",Assert.Single(EconomicCalendar.ImportClassifiedIcs(ics,"Local file","—","other")).Category);
        Assert.Equal(entry,Assert.Single(EconomicCalendar.ImportJson(EconomicCalendar.ExportJson(new[]{entry}))));
        Assert.Throws<InvalidDataException>(()=>EconomicCalendar.ImportClassifiedIcs(ics,"","GR","results"));
        Assert.Throws<InvalidDataException>(()=>EconomicCalendar.ImportClassifiedIcs(ics,"Local file","GR","invalid"));
    }

    [Fact]
    public void CalendarMergeRejectsMalformedConfigurationRows()
    {
        var valid = new EconomicEvent("valid","CPI","GR",Now,"Source");
        var bad = valid with { Id = null! };
        var badCountry = valid with { Id = "bad", Country = null! };
        Assert.Equal(valid,Assert.Single(EconomicCalendar.Merge(new[]{bad,badCountry,valid},Array.Empty<EconomicEvent>())));
    }

    [Fact]
    public void ReleaseDeltasRequireNumericDataAndExplicitUnit()
    {
        var e = new EconomicEvent("1","CPI","GR",Now,"Source",Actual:"2.5",Forecast:"2.2",Previous:"2.8") { Unit = "%" };
        Assert.Equal((0.3m, -0.3m), EconomicCalendar.ReleaseDeltas(e));
        Assert.Equal((null, null), EconomicCalendar.ReleaseDeltas(e with { Unit = null }));
        Assert.Equal((null, -0.3m), EconomicCalendar.ReleaseDeltas(e with { Forecast = "2,2" }));
        Assert.Equal((null, null), EconomicCalendar.ReleaseDeltas(e with { Actual = "2.5%" }));
        Assert.Equal((0m, null), EconomicCalendar.ReleaseDeltas(e with { Forecast = "2.5", Previous = null }));
    }

    [Fact]
    public void CalendarCategoriesFilterAndImport()
    {
        var json = "[{\"Id\":\"1\",\"Title\":\"ACME dividend\",\"Country\":\"GR\",\"StartsAt\":\"2026-12-01T09:00:00Z\",\"Source\":\"ACME\",\"Category\":\"dividend-ex\",\"Unit\":\"EUR\",\"Period\":\"2026\"}," +
                   "{\"Id\":\"2\",\"Title\":\"CPI\",\"Country\":\"GR\",\"StartsAt\":\"2026-12-02T09:00:00Z\",\"Source\":\"Stats\",\"Category\":\"macro\",\"Revised\":\"2.1\"}]";
        var events = EconomicCalendar.ImportJson(json);
        Assert.Equal("EUR", events[0].Unit);
        Assert.Equal("2.1", events[1].Revised);
        Assert.Single(EconomicCalendar.Select(events, Now, 30, 0, null, category: "macro"));
        Assert.Equal(2, EconomicCalendar.Select(events, Now, 30, 0, null).Count);
    }

    [Fact]
    public async Task OfficialCalendarFloatingTimesUseOnlyDocumentedProviderZone()
    {
        const string ics="BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:cpi\r\nSUMMARY:CPI\r\nDTSTART:20261201T083000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var bls=Assert.Single((await EconomicCalendar.FetchUpdateAsync(false,handler:new CalendarFixtureHandler(ics))).Events);
        Assert.Equal(new DateTimeOffset(2026,12,1,13,30,0,TimeSpan.Zero),bls.StartsAt);
        var eu=Assert.Single((await EconomicCalendar.FetchUpdateAsync(true,handler:new CalendarFixtureHandler(ics))).Events);
        Assert.Equal(new DateTimeOffset(2026,12,1,7,30,0,TimeSpan.Zero),eu.StartsAt);
        Assert.Empty(EconomicCalendar.ImportIcs(ics));
        var alias=ics.Replace("DTSTART:","DTSTART;TZID=US-Eastern:");
        Assert.Equal(bls.StartsAt,Assert.Single(EconomicCalendar.ImportIcs(alias)).StartsAt);
        var unknown=ics.Replace("DTSTART:","DTSTART;TZID=Unknown/Zone:");
        var error=await Assert.ThrowsAsync<InvalidDataException>(()=>EconomicCalendar.FetchUpdateAsync(false,handler:new CalendarFixtureHandler(unknown)));
        Assert.Contains("VEVENT=1",error.Message);
        Assert.Contains("TZID=Unknown/Zone",error.Message);
        Assert.DoesNotContain("SUMMARY:CPI",error.Message);
    }

    [Fact]
    public async Task CalendarUpdateRemovesOnlyExplicitSourceCancellations()
    {
        const string active="BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:cpi\r\nSUMMARY:CPI\r\nDTSTART:20261201T133000Z\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        const string cancelled="BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:cpi\r\nSTATUS:CANCELLED\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var bls=Assert.Single((await EconomicCalendar.FetchUpdateAsync(false,handler:new CalendarFixtureHandler(active))).Events);
        var eu=Assert.Single((await EconomicCalendar.FetchUpdateAsync(true,handler:new CalendarFixtureHandler(active))).Events);
        var manual=new EconomicEvent("manual","Manual","GR",bls.StartsAt,"User");
        var absent=bls with {Id="bls-ics-other"};
        var update=await EconomicCalendar.FetchUpdateAsync(false,handler:new CalendarFixtureHandler(cancelled));
        Assert.Empty(update.Events);
        Assert.Contains(bls.Id,update.CancelledIds);
        var result=EconomicCalendar.ApplyUpdate(new[]{bls,eu,manual,absent},update);
        Assert.DoesNotContain(result,e=>e.Id==bls.Id);
        Assert.Contains(result,e=>e.Id==eu.Id);
        Assert.Contains(result,e=>e.Id==manual.Id);
        Assert.Contains(result,e=>e.Id==absent.Id);
        Assert.Empty(EconomicCalendar.ImportIcs(cancelled));
    }

    [Fact]
    public async Task EurostatCalendarPreservesDateWithoutInventingTime()
    {
        const string ics="BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:cpi\r\nSUMMARY:Inflation\r\nDTSTART;VALUE=DATE:20261201\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var handler=new CalendarFixtureHandler(ics);
        var item=Assert.Single(await EconomicCalendar.FetchEurostatScheduleAsync(handler:handler));
        Assert.Equal(EconomicCalendar.EurostatScheduleUrl,handler.RequestUrl);
        Assert.Equal("EU",item.Country);
        Assert.Equal(new DateOnly(2026,12,1),item.ScheduledDate!.Value);
        Assert.Contains("Time unknown",EconomicCalendar.DisplayDate(item,false));
        var now=new DateTimeOffset(2026,12,1,18,0,0,TimeSpan.Zero);
        Assert.Single(EconomicCalendar.Upcoming(new[]{item},now));
        Assert.Empty(EconomicCalendar.Select(new[]{item},now,7,0,null,past:true));
        var exported=EconomicCalendar.ExportIcs(new[]{item});
        Assert.Contains("DTSTART;VALUE=DATE:20261201",exported);
        Assert.Equal(item.ScheduledDate,Assert.Single(EconomicCalendar.ImportIcs(exported,allowDateOnly:true)).ScheduledDate);
        Assert.NotEqual(item.Id,Assert.Single(EconomicCalendar.ImportIcs(ics,allowDateOnly:true)).Id);
    }

    [Fact]
    public async Task OfficialCalendarFetchUsesFixedEndpointAndPreservesManualEntries()
    {
        const string ics="BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:cpi\r\nSUMMARY:CPI\r\nDTSTART:20261201T133000Z\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var handler=new CalendarFixtureHandler(ics);
        var incoming=await EconomicCalendar.FetchBlsScheduleAsync(handler:handler);
        Assert.Equal(EconomicCalendar.BlsScheduleUrl,handler.RequestUrl);
        var item=Assert.Single(incoming);
        Assert.StartsWith("bls-ics-",item.Id);
        Assert.Equal("US",item.Country);
        var manual=new EconomicEvent("manual","Manual","GR",item.StartsAt,"User");
        var merged=EconomicCalendar.Merge(new[]{manual,item},new[]{item with {Title="Updated CPI"}});
        Assert.Equal(2,merged.Count);
        Assert.Contains(merged,e=>e.Id=="manual");
        Assert.Contains(merged,e=>e.Title=="Updated CPI");
        await Assert.ThrowsAsync<InvalidDataException>(()=>EconomicCalendar.FetchBlsScheduleAsync(handler:new CalendarFixtureHandler("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n")));
        await Assert.ThrowsAsync<HttpRequestException>(()=>EconomicCalendar.FetchBlsScheduleAsync(handler:new CalendarFixtureHandler(ics,System.Net.HttpStatusCode.Redirect)));
    }

    private sealed class CalendarFixtureHandler(string content, System.Net.HttpStatusCode status=System.Net.HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? RequestUrl {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            RequestUrl=request.RequestUri?.AbsoluteUri;
            return Task.FromResult(new HttpResponseMessage(status){Content=new StringContent(content)});
        }
    }

    [Fact]
    public void CalendarIcsImportsTimedEventsAndSkipsUnsupportedEntries()
    {
        var ics = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" +
            "BEGIN:VEVENT\r\nUID:one\r\nSUMMARY:Consumer price\\, index\r\n" +
            "DTSTART:20261201T133000Z\r\nURL:http://127.0.0.1/x\r\n" +
            "BEGIN:VALARM\r\nSUMMARY:ignored\r\nEND:VALARM\r\nEND:VEVENT\r\n" +
            "BEGIN:VEVENT\r\nUID:two\r\nSUMMARY:Employment\r\n data\r\n" +
            "DTSTART;TZID=America/New_York:20261202T083000\r\nEND:VEVENT\r\n" +
            "BEGIN:VEVENT\r\nUID:three\r\nSUMMARY:Unknown time\r\nDTSTART;VALUE=DATE:20261203\r\nEND:VEVENT\r\n" +
            "BEGIN:VEVENT\r\nUID:four\r\nSUMMARY:Cancelled\r\nDTSTART:20261203T100000Z\r\nSTATUS:CANCELLED\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var entries = EconomicCalendar.ImportIcs(ics, "BLS", "US");
        Assert.Equal(2, entries.Count);
        Assert.Equal("Consumer price, index", entries[0].Title);
        Assert.Null(entries[0].Url);
        Assert.Equal("Employmentdata", entries[1].Title);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 13, 30, 0, TimeSpan.Zero), entries[1].StartsAt);
        Assert.Equal("macro", entries[1].Category);
        Assert.Equal("US", entries[1].Country);
        Assert.Equal(entries[0].Id, EconomicCalendar.ImportIcs(ics)[0].Id);
        Assert.Throws<InvalidDataException>(() => EconomicCalendar.ImportIcs("BEGIN:VCALENDAR"));
        Assert.Single(EconomicCalendar.ImportIcs(EconomicCalendar.ExportIcs(entries.Take(1))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalendarRevisionNumberDecidesBetweenCopiesInEitherOrder(bool newestFirst)
    {
        static string Copy(string uid, int sequence, string title, bool cancel) =>
            $"BEGIN:VEVENT\r\nUID:{uid}\r\nSEQUENCE:{sequence}\r\nSUMMARY:{title}\r\nDTSTART:20261203T100000Z\r\n" +
            (cancel ? "STATUS:CANCELLED\r\n" : "") + "END:VEVENT\r\n";
        var copies = new[]
        {
            (Older: Copy("moved", 1, "Old", false), Newer: Copy("moved", 2, "New", false)),
            (Older: Copy("restored", 1, "Gone", true), Newer: Copy("restored", 2, "Back", false)),
            (Older: Copy("dropped", 1, "Stale", false), Newer: Copy("dropped", 2, "Dropped", true)),
            (Older: Copy("tie", 3, "Tie", false), Newer: Copy("tie", 3, "Tie", true))
        };
        var ics = "BEGIN:VCALENDAR\r\n" +
            string.Concat(copies.Select(c => newestFirst ? c.Newer + c.Older : c.Older + c.Newer)) + "END:VCALENDAR\r\n";
        var titles = EconomicCalendar.ImportIcs(ics, "BLS", "US").Select(e => e.Title).OrderBy(t => t, StringComparer.Ordinal);
        Assert.Equal(new[] { "Back", "New" }, titles);
    }

    [Fact]
    public async Task CalendarStoredRevisionSurvivesAnOlderLaterDownload()
    {
        static string Calendar(int? sequence, bool cancel) =>
            "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:cpi\r\nSUMMARY:CPI\r\nDTSTART:20261201T133000Z\r\n" +
            (sequence is { } n ? $"SEQUENCE:{n}\r\n" : "") + (cancel ? "STATUS:CANCELLED\r\n" : "") + "END:VEVENT\r\nEND:VCALENDAR\r\n";
        Task<EconomicScheduleUpdate> Download(int? sequence, bool cancel) =>
            EconomicCalendar.FetchUpdateAsync(false, handler: new CalendarFixtureHandler(Calendar(sequence, cancel)));

        var saved = EconomicCalendar.ApplyUpdate(Array.Empty<EconomicEvent>(), await Download(2, false));
        Assert.Equal(2, Assert.Single(saved).Sequence);
        Assert.Equal(2, Assert.Single(EconomicCalendar.ImportJson(EconomicCalendar.ExportJson(saved))).Sequence);
        Assert.Equal(2, Assert.Single(EconomicCalendar.ImportIcs(EconomicCalendar.ExportIcs(saved))).Sequence);
        Assert.Equal(2, Assert.Single(EconomicCalendar.ApplyUpdate(saved, await Download(1, false))).Sequence);
        Assert.Single(EconomicCalendar.ApplyUpdate(saved, await Download(1, true)));
        Assert.Empty(EconomicCalendar.ApplyUpdate(saved, await Download(2, true)));
        Assert.Empty(EconomicCalendar.ApplyUpdate(saved, await Download(null, true)));
        Assert.Equal(3, Assert.Single(EconomicCalendar.ApplyUpdate(saved, await Download(3, false))).Sequence);
    }

    [Fact]
    public void ArchiveReloadValidatesPersistedStoriesAndChanges()
    {
        var path = Path.Combine(Path.GetTempPath(), "opsis-arch-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var now = DateTimeOffset.UtcNow;
            var valid = new ArchivedStory("valid headline", "https://n.example/1", "N", now, new string('x', 800), now);
            var local = valid with { Url = "http://127.0.0.1/x", Title = "local headline" };
            var blank = valid with { Url = "https://n.example/2", Title = " " };
            var changed = new ArticleChange(valid.Url, "old", "new", false, now);
            var payload = new
            {
                Stories = new[] { valid, local, blank },
                Changes = new[] { changed, changed with { Url = local.Url }, changed with { NewTitle = "" } }
            };
            // Legacy BOM-containing files must still load.
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(payload), new System.Text.UTF8Encoding(true));
            var archive = new NewsArchive(path);
            Assert.Equal(1, archive.Count);
            var item = Assert.Single(archive.Search(new NewsQuery("valid")));
            Assert.Equal(valid.Url, item.Url);
            Assert.Equal(600, item.Summary!.Length);
            Assert.Empty(archive.Search(new NewsQuery("local")));
            Assert.Equal(changed, Assert.Single(archive.Changes));

            using (var stream = File.Create(path)) stream.SetLength(32L * 1024 * 1024 + 1);
            Assert.Equal(0, new NewsArchive(path).Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AvailableSearchCombinesLiveAndArchiveBeforeRankingWithoutStaleRevision()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            var archive=new NewsArchive(Path.Combine(dir,"archive.json"));
            var now=DateTimeOffset.UtcNow;
            var old=new NewsItem("Athens old headline","https://example.org/A","Archive",now.AddHours(-2));
            var historical=new NewsItem("Athens historical report","https://example.org/a","Archive",now.AddHours(-3));
            archive.Observe(new[]{old,historical},now);
            var revised=old with{Title="London revised headline",Url=old.Url+"#new",PublishedAt=now};
            var current=new NewsItem("Athens current report","https://example.net/current","Live",now);
            var result=archive.SearchAvailable(new[]{revised,current,current},new NewsQuery("Athens"));
            Assert.Equal(new[]{current.Url,historical.Url},result.Select(n=>n.Url));
            Assert.Equal(2,archive.Count);
            var live=Enumerable.Range(0,NewsSearch.MaxScannedNews)
                .Select(i=>new NewsItem("Unrelated","https://example.net/"+i,"Live",now));
            Assert.Equal(2,archive.SearchAvailable(live,new NewsQuery("Athens")).Count);
        }
        finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }

    [Fact]
    public void TrendEvidenceUsesSameBucketAndCanonicalIdentityAsCounts()
    {
        var a=new NewsItem("Athens report","https://example.org/A","A",Now.AddMinutes(-20));
        var b=a with{Url="https://example.org/a",PublishedAt=Now.AddMinutes(-30)};
        var older=a with{Url="https://example.net/old",PublishedAt=Now.AddHours(-3)};
        var trend=NewsAnalytics.Trend(new[]{a,a with{Url=a.Url+"#alias"},b,older},"Athens",Now,2,2);
        Assert.Equal(2,trend[1].Reports);
        Assert.Equal(new[]{a.Url,b.Url},trend[1].Links);
        Assert.Equal(older.Url,Assert.Single(trend[0].Links));
    }

    [Fact]
    public void IndexedArchiveMatchesLiveSearchAndInvalidatesAfterChanges()
    {
        var path = Path.Combine(Path.GetTempPath(), "opsis-arch-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var now = DateTimeOffset.UtcNow;
            var items = new[]
            {
                new NewsItem("Αθήνα αγορές", "https://n.example/1", "A", now, "Port update"),
                new NewsItem("Port activity", "https://n.example/2", "B", now.AddMinutes(-1), "Αθήνα"),
                new NewsItem("東京 markets", "https://n.example/3", "A", now.AddMinutes(-2), "International report"),
                new NewsItem("po xx or xx rt", "https://n.example/4", "A", now.AddMinutes(-3), "unrelated")
            };
            var archive = new NewsArchive(path);
            archive.Observe(items, now);
            var queries = new[]
            {
                new NewsQuery("αθηνα port"), new NewsQuery("ort"), new NewsQuery("東京"),
                new NewsQuery("port", Source: "A"), new NewsQuery("port", From: now),
                new NewsQuery("port", To: now.AddMinutes(-1)), new NewsQuery("missing"), new NewsQuery(" ")
            };
            foreach (var query in queries)
                Assert.Equal(NewsSearch.Find(items, query).Select(i => i.Url), archive.Search(query).Select(i => i.Url));

            archive.Observe(new[] { items[0] with { Title = "New headline", Summary = "Revised" } }, now.AddMinutes(1));
            Assert.Empty(archive.Search(new NewsQuery("αγορές")));
            Assert.Single(archive.Search(new NewsQuery("revised")));
            archive.Flush(now.AddMinutes(2));
            archive = new NewsArchive(path);
            Assert.Single(archive.Search(new NewsQuery("revised")));
            archive.Observe(Array.Empty<NewsItem>(), now.AddDays(NewsArchive.RetentionDays + 2));
            Assert.Empty(archive.Search(new NewsQuery("revised")));
            archive.Observe(items, now.AddDays(NewsArchive.RetentionDays + 2));
            Assert.NotEmpty(archive.Search(new NewsQuery("port")));
            archive.Clear();
            Assert.Empty(archive.Search(new NewsQuery("port")));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ArchiveStoresSearchesRecordsChangesAndRespectsLimits()
    {
        var path = Path.Combine(Path.GetTempPath(), "opsis-arch-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            // Reload prunes using the actual UTC clock; a fixed historical date expires as CI ages.
            var now = DateTimeOffset.UtcNow;
            var archive = new NewsArchive(path);
            var story = new NewsItem("Original headline about the port", "https://n.example/port", "N", now.AddHours(-2), "first text");
            archive.Observe(new[] { story, new NewsItem("local", "http://192.168.1.1/x", "L", now) }, now);
            Assert.Equal(1, archive.Count);                                         // a local address is never kept
            Assert.True(File.Exists(path));
            archive.Observe(new[] { story with { Title = "Corrected headline about the port" } }, now.AddMinutes(1));
            var change = Assert.Single(archive.Changes);
            Assert.Equal("Original headline about the port", change.OldTitle);
            Assert.Single(archive.Search(new NewsQuery("corrected port")));
            archive.Flush(now.AddMinutes(2));
            Assert.Equal(1, new NewsArchive(path).Count);                           // survives a restart
            archive.Observe(Array.Empty<NewsItem>(), now.AddDays(NewsArchive.RetentionDays + 1));
            Assert.Equal(0, archive.Count);                                          // retention
            archive.Clear();
            Assert.False(File.Exists(path));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ArchiveRetainsActuallyReobservedReportWithoutInventingTextRevision()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            var path=Path.Combine(dir,"archive.json");
            var now=DateTimeOffset.UtcNow;
            var first=now.AddDays(-29);
            var report=new NewsItem("Athens report","https://example.org/A","Original",first,"Summary");
            var archive=new NewsArchive(path);
            archive.Observe(new[]{report},first);
            archive.Observe(new[]{report with{Source="Updated source",PublishedAt=now.AddDays(-1)}},now);
            Assert.Empty(archive.Changes);
            Assert.Equal("Updated source",Assert.Single(archive.Search(new NewsQuery("Athens"))).Source);
            archive.Observe(new[]{report with{Title="Out of order stale revision"}},now.AddHours(-2));
            Assert.Empty(archive.Changes);
            archive.Flush(now);
            archive=new NewsArchive(path);
            Assert.Single(archive.Search(new NewsQuery("Athens")));
            archive.Observe(Array.Empty<NewsItem>(),now.AddDays(2));
            Assert.Equal(1,archive.Count);
            archive.Observe(Array.Empty<NewsItem>(),now.AddDays(31));
            Assert.Equal(0,archive.Count);
        }
        finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }

    [Fact]
    public void ArchiveReloadPrunesExpiredStoriesAndChangesButKeepsRecentOnes()
    {
        var path = Path.Combine(Path.GetTempPath(), "opsis-arch-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var now = DateTimeOffset.UtcNow;
            var expired = now.AddDays(-NewsArchive.RetentionDays - 1);
            var recent = now.AddDays(-NewsArchive.RetentionDays + 1);
            var old = new ArchivedStory("expired headline", "https://n.example/expired", "N", expired, null, expired);
            var current = new ArchivedStory("recent headline", "https://n.example/recent", "N", recent, null, recent);
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
            {
                Stories = new[] { old, current },
                Changes = new[] { new ArticleChange(old.Url, "old", "expired", false, expired),
                    new ArticleChange(current.Url, "old", "recent", false, recent) }
            }));
            var archive = new NewsArchive(path);
            Assert.Equal(1, archive.Count);
            Assert.Equal(current.Url, Assert.Single(archive.Search(new NewsQuery("recent"))).Url);
            Assert.Empty(archive.Search(new NewsQuery("expired")));
            Assert.Equal(current.Url, Assert.Single(archive.Changes).Url);
        }
        finally { File.Delete(path); }
    }

}

public sealed class GeoHomeCountryTests
{
    [Theory]
    [InlineData("Wildfire in Greece forces evacuations")]
    [InlineData("Καιρός σε όλη την Ελλάδα")]
    public void GreeceIsRecognised(string title) =>
        Assert.Equal("GR", NewsGeo.Hint(new NewsItem(title, "https://a.example/1", "A", DateTimeOffset.UtcNow))?.CountryCode);
}

public sealed class DenialDifferenceTests
{
    [Fact]
    public void ADenialByOnlySomeOutletsIsShownAsADifference()
    {
        var now = DateTimeOffset.UtcNow;
        var a = new NewsItem("Ministry confirms the new tax plan", "https://a.example/1", "A", now);
        var b = new NewsItem("Ministry denies the new tax plan", "https://b.example/1", "B", now);
        var cluster = new StoryCluster(a.Url, a.Title, now, new[] { a, b }, 2);
        var diff = Assert.Single(StoryAnalysis.Differences(cluster));
        Assert.Equal("denial", diff.Kind);
        Assert.Single(diff.Sources);
        var both = new StoryCluster(b.Url, b.Title, now, new[] { b, b with { Url = "https://c.example/1", Source = "C" } }, 2);
        Assert.Empty(StoryAnalysis.Differences(both));
    }

    [Fact]
    public void LedgerRejectsMixedIdentityOversellAndDuplicateOrMissingPrices()
    {
        var day=new DateOnly(2020,1,6);
        var at=new DateTimeOffset(2020,1,6,12,0,0,TimeSpan.Zero);
        var buy=new PortfolioTransaction("Athens|XATH|A",at,PortfolioAction.Buy,1,10);
        var sell=new PortfolioTransaction(buy.InstrumentKey,at.AddHours(1),PortfolioAction.Sell,2,10);
        var second=buy with{When=at.AddHours(2)};
        var prices=new[]{new DatedClose(day,10),new DatedClose(day.AddDays(1),11)};
        Assert.Null(MarketMetrics.LedgerValuations(new[]{buy,sell,second},prices));
        Assert.Null(MarketMetrics.LedgerValuations(new[]{buy,second with{InstrumentKey="Athens|XATH|B"}},prices));
        Assert.Null(MarketMetrics.LedgerValuations(new[]{buy},prices.Append(prices[^1]).ToArray()));
        Assert.Null(MarketMetrics.LedgerValuations(new[]{buy with{When=at.AddDays(2)}},prices));
        Assert.Null(MarketMetrics.TimeWeightedReturnPercent(new[]{new ValuationPoint(day,1),new ValuationPoint(day.AddDays(1),-1,-10)}));
    }
}
