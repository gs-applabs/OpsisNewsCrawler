namespace OpsisNewsCrawler.Core;

/// <summary>
/// Editorial cross-source evidence only. Never labels a story as true/false or fabricates citations.
/// Distinct source groups and explicit contradictions are review hints, not proof.
/// </summary>
public sealed record PublisherEvidenceNode(string Publisher,IReadOnlyList<int> ReportIndices);
public sealed record OriginEvidenceNode(string? Agency,IReadOnlyList<int> ReportIndices);

public sealed record ClaimEvidence(string Headline, IReadOnlyList<NewsItem> Reports,
    int PublisherGroups, IReadOnlyList<string> Links, string Caution)
{
    public IReadOnlyList<PublisherEvidenceNode> Publishers {get;init;}=Array.Empty<PublisherEvidenceNode>();
    public IReadOnlyList<OriginEvidenceNode> OriginHints {get;init;}=Array.Empty<OriginEvidenceNode>();
}

public static class FactCheckSupport
{
    public static ClaimEvidence Review(StoryCluster cluster)
    {
        // Do not surface local-network, loopback or malformed URLs in editorial evidence.
        // The source comparison is an outbound-link viewer, never a URL fetcher.
        var real=cluster.Reports.Where(x=>NetGuard.IsPublicHttpUrl(x.Url))
            .DistinctBy(StoryGrouping.ReportId,StringComparer.Ordinal).Take(50).ToArray();
        var publishers=real.Select((item,index)=>(Publisher:PublisherIdentity.Canonical(BreakingEngine.Publisher(item)),Index:index))
            .GroupBy(x=>x.Publisher,StringComparer.OrdinalIgnoreCase)
            .Select(g=>new PublisherEvidenceNode(g.Key,g.Select(x=>x.Index).ToArray()))
            .OrderByDescending(g=>g.ReportIndices.Count).ThenBy(g=>g.Publisher,StringComparer.Ordinal).ToArray();
        var indices=real.Select((item,index)=>(Id:StoryGrouping.ReportId(item),Index:index))
            .ToDictionary(x=>x.Id,x=>x.Index,StringComparer.Ordinal);
        // Hints use the same admitted report set as the evidence panel.
        var admitted=new StoryCluster(cluster.Key,cluster.Headline,cluster.LastUpdate,real,publishers.Count(p=>p.Publisher.Length>0));
        var origins=StoryAnalysis.CommonOrigins(admitted).Select(origin=>new OriginEvidenceNode(origin.Agency,
            origin.Reports.Select(StoryGrouping.ReportId).Where(indices.ContainsKey).Select(id=>indices[id]).Distinct().OrderBy(i=>i).ToArray()))
            .Where(origin=>origin.ReportIndices.Count>=2).ToArray();
        return new ClaimEvidence(cluster.Headline,real,publishers.Count(p=>p.Publisher.Length>0),
            real.Select(x=>x.Url).ToArray(),
            "Multiple headlines are not independent verification. Check original documents, timestamps and retractions.")
            {Publishers=publishers,OriginHints=origins};
    }

    /// <summary>Marks articles containing obvious language of corrections; does not certify them.</summary>
    public static bool MentionsRetraction(NewsItem item)
    {
        var text=Breaking.Normalize(item.Title+" "+(item.Summary??""));
        // Complete words only: "autocorrection" and "correctional" are not correction notices.
        return System.Text.RegularExpressions.Regex.IsMatch(text,
            @"(?<![\p{L}\p{N}])(?:CORRECTIONS?|RETRACTIONS?|WITHDRAWN|ΔΙΟΡΘΩΣΗ|ΔΙΟΡΘΩΣΕΙΣ|ΑΝΑΚΛΗΣΗ|ΑΝΑΚΛΗΣΕΙΣ)(?![\p{L}\p{N}])",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
}
