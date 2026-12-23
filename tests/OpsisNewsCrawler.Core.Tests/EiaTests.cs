using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public class EiaTests
{
    private const string Html = "<table> <tr> <td class='B6'>&nbsp;&nbsp;2026 Oct- 5 to Oct- 9</td> <td class='B3'>130.00</td> <td class='B3'>131.50</td> <td class='B3'>NA</td> <td class='B3'>129.00</td> <td class='B3'>128.00</td> </tr>"
        + " <tr> <td class='B6'>&nbsp;&nbsp;2026 Oct-12 to Oct-16</td> <td class='B3'>129.95</td> <td class='B3'>125.78</td> <td class='B3'>126.55</td> <td class='B3'></td> <td class='B3'></td> </tr> </table>";

    [Fact]
    public void Parse_ReadsWeeklyRows_IntoDailyValues()
    {
        var points = EiaDaily.Parse(Html);
        Assert.Equal(7, points.Count);
        Assert.Equal(new DateTime(2026, 10, 5), points[0].Day);
        Assert.Equal(new DateTime(2026, 10, 9), points[3].Day);          // the "NA" cell is skipped, Thursday keeps its place
        Assert.Equal(new DateTime(2026, 10, 14), points[^1].Day);
        Assert.Equal(126.55m, points[^1].Value);
    }

    [Fact]
    public void Latest_GivesNewestPriceAndChange()
    {
        var q = EiaDaily.Latest(new QuoteInstrument(QuoteSource.Energy, "DCOILBRENTEU", "BRENT", "", "Brent", "$"), Html)!;
        Assert.Equal(126.55m, q.Price);
        Assert.Equal(MarketPriceBasis.Spot, q.Basis);
        Assert.Equal("EIA", q.ObservationProvider);
        Assert.Equal(Math.Round((126.55m - 125.78m) / 125.78m * 100, 2), q.ChangePercent);
    }

    [Fact]
    public void OldSuccessfulFredObservationStillConsultsEiaAndNewestWins()
    {
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var old = new MarketQuote("BRENT", "Brent", 85m, 1m, now.AddDays(-10));
        var newer = old with { AsOf = now.AddDays(-2), Price = 90m };
        Assert.True(FredEnergyProvider.NeedsDailyAlternative(old, now));
        Assert.False(FredEnergyProvider.NeedsDailyAlternative(newer, now));
        Assert.Same(newer, FredEnergyProvider.NewestDaily(old, newer));
        Assert.Same(newer, FredEnergyProvider.NewestDaily(newer, old));
        Assert.Same(old, FredEnergyProvider.NewestDaily(old, null));
        Assert.Same(newer, FredEnergyProvider.NewestDaily(null, newer));
    }

    [Fact]
    public void Latest_OnGarbage_IsNull() =>
        Assert.Null(EiaDaily.Latest(new QuoteInstrument(QuoteSource.Energy, "X", "X", "", "X", "$"), "<html>bot check</html>"));

    [Fact]
    public void FredDailyCsvRejectsFutureInvalidAndConflictingObservations()
    {
        const string csv = "observation_date,DCOILBRENTEU\n2026-12-19,80\n2026-12-20,81\n2026-12-20,82\n2026-12-21,.\n2026-12-22,0\n2026-12-23,-1\n2026-12-24,85\n2026-12-19,80\n2026-12-18,79";
        var points = FredEnergyProvider.ParseDailyCsv(csv, new DateTime(2026,12,23));
        Assert.Equal(2, points.Count);
        Assert.Equal(new DateTime(2026,12,19), points[^1].Day);
        Assert.Equal(80m, points[^1].Value);
    }

    [Theory]
    [InlineData("observation_date,DCOILWTICO", "DCOILBRENTEU")]
    [InlineData("observation_date,DHHNGSP", "DCOILWTICO")]
    [InlineData("observation_date,UNRELATED", "DHHNGSP")]
    [InlineData("not_a_date,DCOILBRENTEU", "DCOILBRENTEU")]
    [InlineData("observation_date,DCOILBRENTEU,extra", "DCOILBRENTEU")]
    [InlineData("2026-12-18,80", "DCOILBRENTEU")]
    public void FredRejectsWrongSeriesAndMalformedHeaders(string header, string requested)
    {
        var csv = header + "\n2026-12-19,81";
        Assert.Empty(FredEnergyProvider.ParseDailyCsv(csv, new DateTime(2026,12,23), requested));
    }

    [Theory]
    [InlineData("observation_date,DCOILBRENTEU", "DCOILBRENTEU")]
    [InlineData("DATE,DCOILWTICO", "DCOILWTICO")]
    [InlineData("\uFEFFobservation_date,DHHNGSP", "DHHNGSP")]
    public void FredAcceptsMatchingSeriesWithSupportedDateHeaders(string header, string requested)
    {
        var row = Assert.Single(FredEnergyProvider.ParseDailyCsv(
            header + "\r\n2026-12-19,81\r\n", new DateTime(2026,12,23), requested));
        Assert.Equal(new DateTime(2026,12,19), row.Day);
        Assert.Equal(81m, row.Value);
    }

    [Theory]
    [InlineData("2026 Oct-5 to Oct-8")]
    [InlineData("2026 Oct-5 to Nov-9")]
    [InlineData("2026 Dec-28 to Jan-2")]
    [InlineData("2026 Oct-6 to Oct-10")]
    public void WeeklyHistoryRejectsInconsistentRange(string range)
    {
        var html = $"<td class='B6'>{range}</td><td class='B3'>81</td>";
        Assert.Empty(EiaDaily.Parse(html));
    }

    [Theory]
    [InlineData("2026 Dec-28 to Jan-1",2027,1,1)]
    [InlineData("2026 Sep-28 to Oct-2",2026,10,2)]
    [InlineData("2026 Oct-5 to oCT-09",2026,10,9)]
    public void WeeklyHistoryKeepsFridayAcrossCalendarBoundaries(string range,int year,int month,int day)
    {
        var html = $"<td class='B6'>{range}</td>" +
            "<td class='B3'>NA</td><td class='B3'></td><td class='B3'>NA</td><td class='B3'></td><td class='B3'>82</td>";
        var row = Assert.Single(EiaDaily.Parse(html));
        Assert.Equal(new DateTime(year,month,day),row.Day);
        Assert.Equal(82m,row.Value);
    }

    [Fact]
    public void WeeklyHistoryRejectsConflictAndSupportsQuotedAttributes()
    {
        const string html = "<td class=\"B6\">2026 Oct-5 to Oct-9</td><td class=\"B3\">81</td><td class=\"B3\">&nbsp;</td><td class=\"B3\">83</td>"
            + "<td class='B6'>2026 Oct-5 to Oct-9</td><td class='B3'>82</td><td class='B3'>NA</td><td class='B3'>83</td>"
            + "<td class='B6'>2026 Oct-6 to Oct-10</td><td class='B3'>999</td>";
        var row = Assert.Single(EiaDaily.Parse(html));
        Assert.Equal(new DateTime(2026,10,7), row.Day);
        Assert.Equal(83m, row.Value);
    }
}
