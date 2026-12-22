using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;
public sealed class P2PriceAlertsTests
{
    [Theory]
    [InlineData(QuoteSource.Energy, 14400)]
    [InlineData(QuoteSource.Metals, 120)]
    [InlineData(QuoteSource.Crypto, 120)]
    public void OldCommodityObservationsDoNotFireLegacyAlerts(QuoteSource source, int minutes)
    {
        var instrument = new QuoteInstrument(source, "ABC", "ABC", "A", "A", "$", enabled:true);
        var rule = new PriceAlert { Source = source, Code = instrument.Code, Threshold = 100 };
        var q = new MarketQuote("ABC", "A", 110m, null, DateTimeOffset.UtcNow.AddMinutes(-minutes));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,q)}));
        Assert.False(rule.Fired);
    }

    [Fact] public void MissingAndStaleQuotesDoNotRearmAndMarginPreventsChatter()
    {
        var instrument=new QuoteInstrument(QuoteSource.Yahoo,"ABC","ABC","A","A","€",enabled:true);
        var rule=new PriceAlert {Source=instrument.Source,Code=instrument.Code,Metric="changePercent",Threshold=5,RearmMargin=1,MaxAgeMinutes=60};
        var quote=new MarketQuote("ABC","A",100,6m,DateTimeOffset.UtcNow);
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote)}));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{ChangePercent=null})}));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{ChangePercent=0m,AsOf=DateTimeOffset.UtcNow.AddHours(-2)})}));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{ChangePercent=4.5m,AsOf=quote.AsOf.AddSeconds(1)})}));
        Assert.True(rule.Fired);
        PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{ChangePercent=4m,AsOf=quote.AsOf.AddSeconds(2)})});
        Assert.False(rule.Fired);
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{AsOf=quote.AsOf.AddSeconds(3)})}));
    }

    [Fact] public void NewestQuoteWinsAndEqualTimeConflictDoesNotRearm()
    {
        var instrument=new QuoteInstrument(QuoteSource.Yahoo,"ABC","ABC","A","A","€",enabled:true);
        var now=DateTimeOffset.UtcNow;
        var rule=new PriceAlert {Source=instrument.Source,Code=instrument.Code,Threshold=100,MaxAgeMinutes=60};
        var old=new MarketQuote("ABC","A",90,null,now.AddMinutes(-5));
        var latest=old with{Price=110,AsOf=now};
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,old),(instrument,latest)}));
        var conflicting=latest with{Price=80};
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,conflicting),(instrument,latest)}));
        Assert.True(rule.Fired);
        PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,conflicting with{AsOf=now.AddSeconds(1)})});
        Assert.False(rule.Fired);
    }

    [Fact] public void FutureObservationCannotMaskCurrentPriceOrRearmLegacyAlert()
    {
        var instrument=new QuoteInstrument(QuoteSource.Yahoo,"ABC","ABC","A","A","€",enabled:true);
        var now=DateTimeOffset.UtcNow;
        var rule=new PriceAlert {Source=instrument.Source,Code=instrument.Code,Threshold=100};
        var valid=new MarketQuote("ABC","A",110,null,now);
        var future=valid with{Price=50,AsOf=now.AddDays(1)};
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,future),(instrument,valid)}));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,future)}));
        Assert.True(rule.Fired);
    }

    [Fact] public void DelayedOlderRefreshCannotRearmOrFireAndClonePreservesWatermark()
    {
        var instrument=new QuoteInstrument(QuoteSource.Yahoo,"ABC","ABC","A","A","€",enabled:true);
        var now=DateTimeOffset.UtcNow;
        var rule=new PriceAlert {Source=instrument.Source,Code=instrument.Code,Threshold=100};
        var latest=new MarketQuote("ABC","A",110,null,now);
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,latest)}));
        var clone=rule.Clone();
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{clone},new[]{(instrument,latest with{Price=80,AsOf=now.AddMinutes(-1)})}));
        Assert.True(clone.Fired);
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{clone},new[]{(instrument,latest with{Price=80,AsOf=now.AddSeconds(1)})}));
        Assert.False(clone.Fired);
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{clone},new[]{(instrument,latest)}));
        Assert.Single(PriceAlertCheck.Evaluate(new[]{clone},new[]{(instrument,latest with{AsOf=now.AddSeconds(2)})}));
        Assert.DoesNotContain("LastObservationAt",System.Text.Json.JsonSerializer.Serialize(clone));
    }

    [Fact] public void DecimalRearmMarginRemainsExactForLargePrices()
    {
        var instrument=new QuoteInstrument(QuoteSource.Yahoo,"ABC","ABC","A","A","€",enabled:true);
        const decimal threshold=1000000000000000000000000m;
        var rule=new PriceAlert {Source=instrument.Source,Code=instrument.Code,Threshold=threshold,RearmMargin=1m};
        var quote=new MarketQuote("ABC","A",threshold,null,DateTimeOffset.UtcNow);
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote)}));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{Price=threshold-0.1m,AsOf=quote.AsOf.AddSeconds(1)})}));
        Assert.True(rule.Fired);
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{Price=threshold-1m,AsOf=quote.AsOf.AddSeconds(2)})}));
        Assert.False(rule.Fired);
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,quote with{AsOf=quote.AsOf.AddSeconds(3)})}));
    }

    [Fact] public void PercentChangeAlertFiresOnlyOnKnownValueAndRearms()
    {
        var instrument=new QuoteInstrument(QuoteSource.Yahoo,"ABC","ABC","A","A","€",enabled:true);
        var rule=new PriceAlert {Source=instrument.Source,Code=instrument.Code,Metric="changePercent",Threshold=5,Above=true};
        var blank=new MarketQuote("ABC","A",100,null,DateTimeOffset.UtcNow);
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,blank)}));
        var up=blank with{ChangePercent=6m};
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,up)}));
        Assert.Empty(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,up)}));
        PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,blank with{ChangePercent=2m,AsOf=blank.AsOf.AddSeconds(1)})});
        Assert.Single(PriceAlertCheck.Evaluate(new[]{rule},new[]{(instrument,up with{AsOf=blank.AsOf.AddSeconds(2)})}));
        Assert.Equal("changePercent",rule.Clone().Metric);
        var negative=new PriceAlert {Source=instrument.Source,Code=instrument.Code,
            Metric="changePercent",Threshold=-5,Above=false};
        var down=blank with { ChangePercent=-6m };
        Assert.Single(PriceAlertCheck.Evaluate(new[]{negative},new[]{(instrument,down)}));
        var config=new AppConfig { PriceAlerts=new(){negative.Clone()} };
        config.Normalize();
        Assert.Single(config.PriceAlerts);
    }
}
