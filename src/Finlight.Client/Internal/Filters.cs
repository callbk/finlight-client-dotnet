using System.Text.Json.Nodes;

namespace Finlight.Internal;

/// <summary>The six filters raw delivers (contract 3.2): raw is delivered before tagging.</summary>
internal interface IRawFilters
{
    public string? Query { get; }

    public IReadOnlyList<string>? Sources { get; }

    public IReadOnlyList<string>? ExcludeSources { get; }

    public IReadOnlyList<SourceType>? SourceTypes { get; }

    public IReadOnlyList<SourceType>? ExcludeSourceTypes { get; }

    public IReadOnlyList<string>? Languages { get; }
}

/// <summary>The 19 article filters shared by search, stream and webhooks (contract 2.2).</summary>
internal interface IArticleFilters : IRawFilters
{
    public IReadOnlyList<string>? OptInSources { get; }

    public IReadOnlyList<string>? Tickers { get; }

    public IReadOnlyList<string>? Countries { get; }

    public IReadOnlyList<string>? Categories { get; }

    public bool? HasContent { get; }

    public IReadOnlyList<CompanyRole>? Roles { get; }

    public double? MinRelevance { get; }

    public IReadOnlyList<string>? Sectors { get; }

    public IReadOnlyList<string>? CompanyCountries { get; }

    public IReadOnlyList<string>? Exchanges { get; }

    public IReadOnlyList<EventType>? EventTypes { get; }

    public IReadOnlyList<EventDirection>? EventDirections { get; }

    public Importance? MinImportance { get; }
}

/// <summary>The wire keys of the filters, in kit order. The one place the lists are written.</summary>
internal static class FilterKeys
{
    public static readonly IReadOnlyList<string> Article =
    [
        "query", "sources", "optInSources", "excludeSources", "sourceTypes", "excludeSourceTypes", "languages", "tickers", "countries",
        "categories", "hasContent", "roles", "minRelevance", "sectors", "companyCountries", "exchanges", "eventTypes", "eventDirections",
        "minImportance",
    ];

    public static readonly IReadOnlyList<string> Raw = ["query", "sources", "excludeSources", "sourceTypes", "excludeSourceTypes", "languages"];
}

/// <summary>
/// Writes the filters into a request body or subscribe frame, with the local value checks search always had:
/// languages must not be empty, minRelevance is 0 to 1, lists hold no null. Only keys the user set are written.
/// </summary>
internal static class FilterWriter
{
    public static void Write(JsonObject target, IRawFilters f)
    {
        Requests.AddString(target, "query", f.Query);
        Requests.AddList(target, "sources", f.Sources);
        Requests.AddList(target, "excludeSources", f.ExcludeSources);
        Requests.AddList(target, "sourceTypes", f.SourceTypes?.Select(r => r.Value).ToList());
        Requests.AddList(target, "excludeSourceTypes", f.ExcludeSourceTypes?.Select(r => r.Value).ToList());
        if (f.Languages is not null && f.Languages.Count == 0)
        {
            throw new FinlightValidationException("languages must not be empty (leave it unset for the server default)", "languages");
        }

        Requests.AddList(target, "languages", f.Languages);
    }

    public static void Write(JsonObject target, IArticleFilters f)
    {
        Write(target, (IRawFilters)f);
        Requests.AddList(target, "optInSources", f.OptInSources);
        Requests.AddList(target, "tickers", f.Tickers);
        Requests.AddList(target, "countries", f.Countries);
        Requests.AddList(target, "categories", f.Categories);
        Requests.AddBool(target, "hasContent", f.HasContent);
        Requests.AddList(target, "roles", f.Roles?.Select(r => r.Value).ToList());
        if (f.MinRelevance is { } minRelevance)
        {
            if (double.IsNaN(minRelevance) || minRelevance < 0 || minRelevance > 1)
            {
                throw new FinlightValidationException("minRelevance must be between 0 and 1", "minRelevance");
            }

            target["minRelevance"] = minRelevance;
        }

        Requests.AddList(target, "sectors", f.Sectors);
        Requests.AddList(target, "companyCountries", f.CompanyCountries);
        Requests.AddList(target, "exchanges", f.Exchanges);
        Requests.AddList(target, "eventTypes", f.EventTypes?.Select(r => r.Value).ToList());
        Requests.AddList(target, "eventDirections", f.EventDirections?.Select(r => r.Value).ToList());
        Requests.AddString(target, "minImportance", f.MinImportance?.Value);
    }
}
