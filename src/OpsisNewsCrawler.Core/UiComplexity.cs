namespace OpsisNewsCrawler.Core;

/// <summary>Progressive settings disclosure; defaults to full visibility for existing installations.</summary>
public static class UiComplexity
{
    public static int Parse(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "simple" => 0, "advanced" => 1, _ => 2
    };

    public static string ToText(int index) => index switch
    {
        0 => "simple", 1 => "advanced", _ => "expert"
    };
}
