using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class FrankfurterFxTests
{
    private static QuoteInstrument Pair(string code)=>new(QuoteSource.Currency,code,code,code,code,"");
    private static readonly DateTime Through=new(2026,12,23);

    [Fact]
    public void UsesOneRecordedDateForBothSidesOfCrossRate()
    {
        const string json="""{"base":"EUR","rates":{"2026-12-22":{"USD":1.2,"GBP":0.8},"2026-12-23":{"USD":1.25,"GBP":0.75},"2026-12-24":{"USD":9,"GBP":9}}}""";
        var rates=FrankfurterFxProvider.ParseRates(json,new[]{Pair("USDGBP"),Pair("EURUSD")},Through);
        Assert.Equal(2,rates.Count);
        Assert.Equal(0.6m,rates[0].Price);
        Assert.Equal(1.25m,rates[1].Price);
        Assert.All(rates,q=>{Assert.Equal(new DateTimeOffset(Through,TimeSpan.Zero),q.AsOf);Assert.True(q.Delayed);});
    }

    [Theory]
    [InlineData("""{"base":"USD","rates":{"2026-12-23":{"GBP":0.8}}}""")]
    [InlineData("""{"base":"EUR","rates":{}}""")]
    [InlineData("""{"base":"EUR","rates":{"2026-12-24":{"USD":1.2}}}""")]
    [InlineData("""{"base":"EUR","rates":{"2026-12-23":{"USD":-1.2}}}""")]
    [InlineData("""{"base":"EUR","rates":{"2026-12-23":{"USD":1.2,"USD":1.3}}}""")]
    [InlineData("""{"base":"EUR","rates":{"2026-12-23":{"USD":1.2},"2026-12-23":{"USD":1.3}}}""")]
    [InlineData("""{"base":"EUR","rates":{"2026-12-23":{"EUR":2,"USD":1.2}}}""")]
    public void RejectsWrongBaseEmptyFutureNegativeAndAmbiguousRows(string json)
        =>Assert.Empty(FrankfurterFxProvider.ParseRates(json,new[]{Pair("EURUSD")},Through));

    [Fact]
    public void MissingCurrencyOnLatestDateIsNotReplacedByAnotherDay()
    {
        const string json="""{"base":"EUR","rates":{"2026-12-22":{"USD":1.2,"GBP":0.8},"2026-12-23":{"USD":1.25}}}""";
        var rates=FrankfurterFxProvider.ParseRates(json,new[]{Pair("USDGBP"),Pair("EURUSD")},Through);
        var one=Assert.Single(rates);Assert.Equal(QuoteService.KeyOf(Pair("EURUSD")),one.InstrumentKey);
    }

    [Theory]
    [InlineData("EURUSD",true)]
    [InlineData("EUR/EU",false)]
    [InlineData("EURUSD&",false)]
    [InlineData("EUR123",false)]
    [InlineData("EUREUR",false)]
    public void RejectsMalformedPairCodes(string code,bool valid)=>Assert.Equal(valid,FrankfurterFxProvider.ValidPair(code));
}
