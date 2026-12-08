using System.Net.WebSockets;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Finlight.Internal;
using Finlight.Tests.Support;

namespace Finlight.Tests.Unit;

/// <summary>
/// One filter set on search, stream and raw stream; dedupe on eventId; frame metadata; the
/// review-focus cases of the channel-parity release.
/// </summary>
public sealed class ChannelParityTests
{
    private const string Admitted = """{"event":"connection.admitted","payloadVersion":3,"data":{"leaseId":"l","serverNow":1,"clientNonce":"n"}}""";

    // Written out from contract.md 2.2 and 3.2, not derived from the SDK.
    private static readonly string[] ArticleKeys =
    [
        "query", "sources", "optInSources", "excludeSources", "sourceTypes", "excludeSourceTypes", "languages", "tickers", "countries",
        "categories", "hasContent", "roles", "minRelevance", "sectors", "companyCountries", "exchanges", "eventTypes", "eventDirections",
        "minImportance",
    ];

    private static readonly string[] RawKeys = ["query", "sources", "excludeSources", "sourceTypes", "excludeSourceTypes", "languages"];

    private static string Article(string id, string eventId, string evt = "article.created", JsonObject? meta = null)
    {
        var frame = new JsonObject
        {
            ["eventId"] = eventId,
            ["event"] = evt,
            ["occurredAt"] = "2026-09-18T12:03:05.123Z",
            ["payloadVersion"] = 3,
            ["data"] = new JsonObject
            {
                ["id"] = id,
                ["link"] = "https://x.example/" + id,
                ["source"] = new JsonObject { ["domain"] = "x.example" },
                ["title"] = "t",
                ["availableAt"] = "2026-11-24T00:00:00.000Z",
                ["firstSeenAt"] = "2026-11-23T00:00:00.000Z",
            },
        };
        if (meta is not null)
        {
            foreach (var (key, value) in meta)
            {
                frame[key] = value?.DeepClone();
            }
        }

        return frame.ToJsonString();
    }

    private static string Wire(PropertyInfo property)
        => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? property.Name;

    private static string[] WireNames<T>() => [.. typeof(T).GetProperties().Select(Wire).Order(StringComparer.Ordinal)];

    private static string[] Sorted(IEnumerable<string> names) => [.. names.Order(StringComparer.Ordinal)];

    // ---- one filter set ------------------------------------------------------------------

    [Fact]
    public void KeyLists_AreTheContractLists()
    {
        Assert.Equal(ArticleKeys, FilterKeys.Article);
        Assert.Equal(RawKeys, FilterKeys.Raw);
        Assert.All(FilterKeys.Raw, key => Assert.Contains(key, FilterKeys.Article));
    }

    [Fact]
    public void Types_CarryExactlyTheContractFilters()
    {
        string[] searchChannel = ["from", "to", "orderBy", "order", "limit", "cursor", "include"];
        Assert.Equal(Sorted([.. ArticleKeys, .. searchChannel]), WireNames<SearchParams>());
        Assert.Equal(Sorted([.. ArticleKeys, "include", "includeUpdates", "clientNonce"]), WireNames<StreamParams>());
        Assert.Equal(Sorted([.. RawKeys, "includeUpdates", "clientNonce"]), WireNames<RawStreamParams>());
    }

    [Fact]
    public void RenamedFilters_AreGoneFromStreamAndRaw()
    {
        Assert.Null(typeof(StreamParams).GetProperty("Language"));
        Assert.Null(typeof(StreamParams).GetProperty("ExcludeEmptyContent"));
        Assert.Null(typeof(RawStreamParams).GetProperty("Language"));
        Assert.NotNull(typeof(StreamParams).GetProperty("Languages"));
        Assert.NotNull(typeof(StreamParams).GetProperty("HasContent"));
        Assert.NotNull(typeof(RawStreamParams).GetProperty("Languages"));
    }

    [Fact]
    public void Types_KeepTheReleasedPropertyTypes()
    {
        // The 3.0-era typing stays: not set is null, lists are read-only lists, flags are bool?.
        Assert.Equal(typeof(bool?), typeof(StreamParams).GetProperty("HasContent")!.PropertyType);
        Assert.Equal(typeof(double?), typeof(StreamParams).GetProperty("MinRelevance")!.PropertyType);
        Assert.Equal(typeof(IReadOnlyList<string>), typeof(StreamParams).GetProperty("Languages")!.PropertyType);
        Assert.Equal(typeof(IReadOnlyList<string>), typeof(RawStreamParams).GetProperty("Languages")!.PropertyType);
        Assert.Equal(typeof(string), typeof(StreamParams).GetProperty("ClientNonce")!.PropertyType);
        foreach (var key in ArticleKeys)
        {
            var onSearch = typeof(SearchParams).GetProperties().Single(p => Wire(p) == key);
            var onStream = typeof(StreamParams).GetProperties().Single(p => Wire(p) == key);
            Assert.Equal(onSearch.PropertyType, onStream.PropertyType);
        }
    }

    private static StreamParams FullStream() => new()
    {
        Query = "q",
        Sources = ["a"],
        OptInSources = ["b"],
        ExcludeSources = ["c"],
        SourceTypes = [SourceType.Newswire],
        ExcludeSourceTypes = [SourceType.Blog],
        Languages = ["en", "de"],
        Tickers = ["X"],
        Countries = ["US"],
        Categories = ["m"],
        HasContent = true,
        Roles = [CompanyRole.Acquirer],
        MinRelevance = 0.5,
        Sectors = ["Tech"],
        CompanyCountries = ["US"],
        Exchanges = ["XNAS"],
        EventTypes = [EventType.Mna],
        EventDirections = [EventDirection.Positive],
        MinImportance = Importance.High,
        Include = [IncludeBlock.Companies],
        IncludeUpdates = true,
        ClientNonce = "mine",
    };

    [Fact]
    public void StreamFrame_CarriesAllNineteenFilters_AndKeysFollowTheList()
    {
        var frame = Requests.StreamSubscribe(FullStream());
        Assert.Equal(Sorted([.. ArticleKeys, "payloadVersion", "include", "includeUpdates", "clientNonce"]), Sorted(frame.Select(p => p.Key)));
        Assert.Equal("""["en","de"]""", frame["languages"]!.ToJsonString());
        Assert.True(frame["hasContent"]!.GetValue<bool>());
        Assert.Equal(0.5, frame["minRelevance"]!.GetValue<double>());
        Assert.Equal("""["acquirer"]""", frame["roles"]!.ToJsonString());
        Assert.Equal("""["mna"]""", frame["eventTypes"]!.ToJsonString());
        Assert.Equal("high", frame["minImportance"]!.GetValue<string>());
        Assert.Equal("mine", frame["clientNonce"]!.GetValue<string>());
        Assert.False(frame.ContainsKey("language"));
        Assert.False(frame.ContainsKey("excludeEmptyContent"));
    }

    [Fact]
    public void RawFrame_CarriesTheSixRawFilters()
    {
        var frame = Requests.RawSubscribe(new RawStreamParams
        {
            Query = "q",
            Sources = ["a"],
            ExcludeSources = ["c"],
            SourceTypes = [SourceType.Newswire],
            ExcludeSourceTypes = [SourceType.Blog],
            Languages = ["en"],
            IncludeUpdates = false,
            ClientNonce = "mine",
        });
        Assert.Equal(Sorted([.. RawKeys, "payloadVersion", "includeUpdates", "clientNonce"]), Sorted(frame.Select(p => p.Key)));
        Assert.False(frame.ContainsKey("include"));
    }

    [Fact]
    public void SearchBody_KeepsAllNineteenFiltersAndTheChannelKeys()
    {
        var body = Requests.SearchBody(new SearchParams
        {
            Query = "q",
            Sources = ["a"],
            OptInSources = ["b"],
            ExcludeSources = ["c"],
            SourceTypes = [SourceType.Newswire],
            ExcludeSourceTypes = [SourceType.Blog],
            Languages = ["en"],
            Tickers = ["X"],
            Countries = ["US"],
            Categories = ["m"],
            HasContent = false,
            Roles = [CompanyRole.Target],
            MinRelevance = 0,
            Sectors = ["s"],
            CompanyCountries = ["US"],
            Exchanges = ["XNAS"],
            EventTypes = [EventType.Mna],
            EventDirections = [EventDirection.Negative],
            MinImportance = Importance.Low,
            Limit = 5,
            Cursor = "c",
            Include = [IncludeBlock.Content],
        });
        Assert.Equal(Sorted([.. ArticleKeys, "limit", "cursor", "include"]), Sorted(body.Select(p => p.Key)));
    }

    // ---- Review Focus 5: absent, false, [] ------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Subscribe_SendsWhatTheUserSet_AndNothingElse(bool raw)
    {
        await using var ws = await WsMock.StartAsync();
        var args = raw
            ? new JsonObject { ["sources"] = new JsonArray(), ["excludeSourceTypes"] = new JsonArray(), ["clientNonce"] = "mine" }
            : new JsonObject
            {
                ["query"] = "q",
                ["hasContent"] = false,
                ["tickers"] = new JsonArray(),
                ["sources"] = new JsonArray(),
                ["roles"] = new JsonArray(),
                ["minRelevance"] = 0,
                ["clientNonce"] = "mine",
            };
        await using var probe = new StreamProbe(ws).Start(raw, args, Kit.ApiKey, "factory");
        var sent = (await (await ws.NextDialAsync()).Conn!.NextAsync("subscribe"))!.AsObject();
        var expected = raw
            ? """{"payloadVersion":3,"sources":[],"excludeSourceTypes":[],"clientNonce":"mine"}"""
            : """{"payloadVersion":3,"query":"q","hasContent":false,"tickers":[],"sources":[],"roles":[],"minRelevance":0,"clientNonce":"mine"}""";
        Assert.Equal(Kit.Canonical(expected), Kit.Canonical(sent));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Subscribe_WithoutParameters_HoldsOnlyPayloadVersionAndNonce(bool raw)
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(raw, [], Kit.ApiKey, "factory");
        var sent = (await (await ws.NextDialAsync()).Conn!.NextAsync("subscribe"))!.AsObject();
        Assert.Equal("""{"clientNonce":"factory","payloadVersion":3}""", Kit.Canonical(sent));
    }

    // ---- Review Focus 4: raw takes no enrichment filter and no include ----------------------

    [Theory]
    [InlineData("Roles")]
    [InlineData("MinRelevance")]
    [InlineData("EventTypes")]
    [InlineData("EventDirections")]
    [InlineData("MinImportance")]
    [InlineData("Tickers")]
    [InlineData("Countries")]
    [InlineData("Categories")]
    [InlineData("HasContent")]
    [InlineData("OptInSources")]
    [InlineData("Sectors")]
    [InlineData("CompanyCountries")]
    [InlineData("Exchanges")]
    [InlineData("Include")]
    public void RawParams_CannotSetEnrichmentFiltersOrInclude(string property)
        => Assert.Null(typeof(RawStreamParams).GetProperty(property));

    // ---- local value checks, as search does them, on every channel ---------------------------

    [Fact]
    public async Task LocalChecks_AreTheSameOnSearchStreamAndRaw()
    {
        await using var ws = await WsMock.StartAsync();
        using var client = new FinlightClient(new FinlightConfig { ApiKey = Kit.ApiKey, WssUrl = ws.Url });

        var emptyStream = Assert.Throws<FinlightValidationException>(() => client.StreamAsync(new StreamParams { Languages = [] }));
        var emptyRaw = Assert.Throws<FinlightValidationException>(() => client.RawStreamAsync(new RawStreamParams { Languages = [] }));
        var emptySearch = Assert.Throws<FinlightValidationException>(() => Requests.SearchBody(new SearchParams { Languages = [] }));
        Assert.Equal("languages", emptyStream.Param);
        Assert.Equal(emptySearch.Message, emptyStream.Message);
        Assert.Equal(emptySearch.Message, emptyRaw.Message);

        foreach (var bad in new[] { 1.5, -0.1, double.NaN })
        {
            var stream = Assert.Throws<FinlightValidationException>(() => client.StreamAsync(new StreamParams { MinRelevance = bad }));
            var search = Assert.Throws<FinlightValidationException>(() => Requests.SearchBody(new SearchParams { MinRelevance = bad }));
            Assert.Equal("minRelevance", stream.Param);
            Assert.Equal(search.Message, stream.Message);
        }

        Assert.Throws<FinlightValidationException>(() => client.StreamAsync(new StreamParams { Tickers = ["A", null!] }));
        Assert.Equal("clientNonce", Assert.Throws<FinlightValidationException>(() => client.StreamAsync(new StreamParams { ClientNonce = "" })).Param);
        Assert.Equal("clientNonce", Assert.Throws<FinlightValidationException>(() => client.RawStreamAsync(new RawStreamParams { ClientNonce = "" })).Param);
        Assert.Equal(0, ws.DialCount);
    }

    // ---- clientNonce ---------------------------------------------------------------------

    [Fact]
    public async Task ClientNonce_SetByTheUser_GoesOutOnEveryConnection()
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, new JsonObject { ["clientNonce"] = "mine" }, Kit.ApiKey, "factory");
        var first = (await (await ws.NextDialAsync()).Conn!.NextAsync("subscribe"))!;
        Assert.Equal("mine", first["clientNonce"]!.GetValue<string>());
        var conn = ws.Dials[0].Conn!;
        await conn.SendAsync(Admitted);
        await conn.CloseAsync(WebSocketCloseStatus.EndpointUnavailable);
        await Wait.ForAsync(() => probe.Scheduled.Count == 1, "the reconnect");
        await probe.AdvanceAsync(probe.Scheduled[0].Delay);
        var second = (await (await ws.NextDialAsync()).Conn!.NextAsync("re-subscribe", skipPings: true))!;
        Assert.Equal("mine", second["clientNonce"]!.GetValue<string>());
    }

    // ---- frame metadata ------------------------------------------------------------------

    [Fact]
    public async Task FrameMetadata_ReachesTheItem_AndAbsentStaysNull()
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, [], Kit.ApiKey, "n");
        var conn = (await ws.NextDialAsync()).Conn!;
        await conn.NextAsync("subscribe");
        await conn.SendAsync(Admitted);
        await conn.SendAsync(Article("a1", "evt_1", "article.updated", new JsonObject { ["changedFields"] = new JsonArray("title", "sentiment") }));
        await conn.SendAsync("""{"event":"article.created","data":{"id":"a2","link":"https://x.example/a2","source":{"domain":"x.example"},"title":"t","firstSeenAt":"2026-11-23T00:00:00.000Z"}}""");
        await conn.SendAsync(Article("a3", "evt_3", "article.created", new JsonObject { ["occurredAt"] = 5, ["payloadVersion"] = "3", ["changedFields"] = "title", ["futureField"] = true }));
        await Wait.ForAsync(() => probe.Items.Count == 3, "three items");
        var items = probe.Items;

        Assert.Equal("evt_1", items[0].EventId);
        Assert.Equal("2026-09-18T12:03:05.123Z", items[0].OccurredAt);
        Assert.Equal(3, items[0].PayloadVersion);
        Assert.Equal(["title", "sentiment"], items[0].ChangedFields);

        // No metadata on the frame: all four stay null, and the frame still arrives.
        Assert.Null(items[1].EventId);
        Assert.Null(items[1].OccurredAt);
        Assert.Null(items[1].PayloadVersion);
        Assert.Null(items[1].ChangedFields);

        // Wrong types are null, never a failure.
        Assert.Equal("evt_3", items[2].EventId);
        Assert.Null(items[2].OccurredAt);
        Assert.Null(items[2].PayloadVersion);
        Assert.Null(items[2].ChangedFields);
        Assert.Empty(probe.Errors);
    }

    [Fact]
    public async Task FrameWithoutEventId_IsDeliveredEveryTime()
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, [], Kit.ApiKey, "n");
        var conn = (await ws.NextDialAsync()).Conn!;
        await conn.NextAsync("subscribe");
        var bare = """{"event":"article.created","payloadVersion":3,"data":{"id":"a","link":"https://x.example/a","source":{"domain":"x.example"},"title":"t","firstSeenAt":"2026-11-23T00:00:00.000Z"}}""";
        await conn.SendAsync(bare);
        await conn.SendAsync(bare);
        await Wait.ForAsync(() => probe.Items.Count == 2, "both frames");
        Assert.Empty(probe.Duplicates);
    }

    // ---- Review Focus 1: reconnect keeps the cache ------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconnect_KeepsTheCache_ReplayDropped_UpdateDelivered(bool raw)
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(raw, [], Kit.ApiKey, "n");
        var first = (await ws.NextDialAsync()).Conn!;
        await first.NextAsync("subscribe");
        await first.SendAsync(Admitted);
        await first.SendAsync(Article("a1", "evt_1"));
        await Wait.ForAsync(() => probe.Items.Count == 1, "the first item");

        await first.CloseAsync(WebSocketCloseStatus.EndpointUnavailable);
        await Wait.ForAsync(() => probe.Scheduled.Count == 1, "the reconnect");
        Assert.Equal(ReconnectReason.Closed, probe.Scheduled[0].Reason);
        await probe.AdvanceAsync(probe.Scheduled[0].Delay);

        var second = (await ws.NextDialAsync()).Conn!;
        await second.NextAsync("re-subscribe", skipPings: true);
        await second.SendAsync(Admitted);
        await second.SendAsync(Article("a1", "evt_1"));
        await Wait.ForAsync(() => probe.Duplicates.Count == 1, "the replay dropped");
        await second.SendAsync(Article("a1", "evt_2", "article.updated"));
        await Wait.ForAsync(() => probe.Items.Count == 2, "the update");

        Assert.Equal(["evt_1"], probe.Duplicates);
        Assert.Equal([("created", "evt_1"), ("updated", "evt_2")], probe.Items.Select(i => (i.Kind.Value, i.EventId!)));
    }

    // ---- Review Focus 2: parallel streams share nothing ---------------------------------------

    [Fact]
    public async Task ParallelStreams_OfOneClient_DoNotShareACache()
    {
        await using var ws = await WsMock.StartAsync();
        using var client = new FinlightClient(new FinlightConfig { ApiKey = Kit.ApiKey, WssUrl = ws.Url });
        await using var one = client.StreamAsync(new StreamParams { Include = [IncludeBlock.Companies] });
        await using var two = client.StreamAsync(new StreamParams { Include = [IncludeBlock.Events] });
        var left = Take(one, 1);
        var right = Take(two, 1);
        var a = (await ws.NextDialAsync()).Conn!;
        var b = (await ws.NextDialAsync()).Conn!;
        await a.NextAsync("subscribe");
        await b.NextAsync("subscribe");
        await a.SendAsync(Article("same", "evt_same"));
        await b.SendAsync(Article("same", "evt_same"));
        var one1 = await left.WaitAsync(TimeSpan.FromSeconds(10));
        var two1 = await right.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("evt_same", Assert.Single(one1).EventId);
        Assert.Equal("evt_same", Assert.Single(two1).EventId);
    }

    private static Task<List<StreamEvent>> Take(FinlightStream stream, int count) => Task.Run(async () =>
    {
        var list = new List<StreamEvent>();
        await foreach (var item in stream)
        {
            list.Add(item);
            if (list.Count == count)
            {
                break;
            }
        }

        return list;
    });

    // ---- Review Focus 3: the cache is bounded -------------------------------------------------

    [Fact]
    public void TheCap_IsTenThousand_AndTheDefault()
    {
        Assert.Equal(10_000, FinlightConfig.MaxDedupeCacheSize);
        Assert.Equal(10_000, new FinlightConfig { ApiKey = "k" }.DedupeCacheSize);
    }

    [Theory]
    [InlineData(10_000)]
    [InlineData(50_000)]
    public async Task Cache_ForgetsTheOldestAfterTheCap(int configured)
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, [], Kit.ApiKey, "n", c => c with { DedupeCacheSize = configured });
        var conn = (await ws.NextDialAsync()).Conn!;
        await conn.NextAsync("subscribe");
        await conn.SendAsync(Admitted);
        for (var i = 1; i <= 10_001; i++)
        {
            await conn.SendAsync(Article("a", "evt_" + i));
        }

        await Wait.ForAsync(() => probe.Frames >= 10_002, "every frame handled", 60_000);
        await probe.SettleAsync();
        Assert.Equal(10_001, probe.Items.Count);

        await conn.SendAsync(Article("a", "evt_2"));
        await conn.SendAsync(Article("a", "evt_10001"));
        await conn.SendAsync(Article("a", "evt_1"));
        await Wait.ForAsync(() => probe.Frames >= 10_005, "the repeats handled", 60_000);
        await probe.SettleAsync();
        Assert.Equal(["evt_2", "evt_10001"], probe.Duplicates);
        Assert.Equal(10_002, probe.Items.Count);
        Assert.Equal("evt_1", probe.Items[^1].EventId);
    }

    [Fact]
    public async Task Cache_IsFifo_AHitDoesNotRefreshAnId()
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, [], Kit.ApiKey, "n", c => c with { DedupeCacheSize = 3 });
        var conn = (await ws.NextDialAsync()).Conn!;
        await conn.NextAsync("subscribe");
        foreach (var id in new[] { "evt_1", "evt_2", "evt_3", "evt_1", "evt_4", "evt_1" })
        {
            await conn.SendAsync(Article("a", id));
        }

        await Wait.ForAsync(() => probe.Frames >= 6, "every frame handled");
        await probe.SettleAsync();
        // evt_1 was a hit but kept its place, so evt_4 pushed it out and it is new again.
        Assert.Equal(["evt_1"], probe.Duplicates);
        Assert.Equal(["evt_1", "evt_2", "evt_3", "evt_4", "evt_1"], probe.Items.Select(i => i.EventId));
    }

    [Fact]
    public async Task CacheSizeZero_TurnsDedupeOff()
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, [], Kit.ApiKey, "n", c => c with { DedupeCacheSize = 0 });
        var conn = (await ws.NextDialAsync()).Conn!;
        await conn.NextAsync("subscribe");
        await conn.SendAsync(Article("a", "evt_1"));
        await conn.SendAsync(Article("a", "evt_1"));
        await Wait.ForAsync(() => probe.Items.Count == 2, "both frames delivered");
        Assert.Empty(probe.Duplicates);
    }

    [Theory]
    [InlineData(50_000, 1)]
    [InlineData(10_000, 0)]
    [InlineData(0, 0)]
    [InlineData(500, 0)]
    public void CacheSizeAboveTheCap_WarnsOnce(int configured, int warnings)
    {
        var logs = new CapturingLoggerFactory();
        using var client = new FinlightClient(new FinlightConfig { ApiKey = Kit.ApiKey, LoggerFactory = logs, DedupeCacheSize = configured });
        var lines = logs.Lines.Where(l => l.Level == Microsoft.Extensions.Logging.LogLevel.Warning && l.Text.Contains("dedupeCacheSize", StringComparison.Ordinal)).ToList();
        Assert.Equal(warnings, lines.Count);
        if (warnings == 1)
        {
            Assert.Equal("dedupeCacheSize 50000 is above the maximum; using 10000", lines[0].Text);
        }
    }

    [Fact]
    public void EventIdCache_IsThreadSafe()
    {
        var cache = new EventIdCache(1000);
        var fresh = 0;
        Parallel.For(0, 8, _ =>
        {
            for (var i = 0; i < 500; i++)
            {
                if (cache.Add("evt_" + i))
                {
                    Interlocked.Increment(ref fresh);
                }
            }
        });
        Assert.Equal(500, fresh);
        Assert.Equal(500, cache.Count);
    }

    // ---- errors[].issue from the detail -------------------------------------------------------

    [Fact]
    public async Task StreamValidationError_TakesTheIssueOfTheDetail_ConstraintsAsFallback()
    {
        await using var ws = await WsMock.StartAsync();
        await using var probe = new StreamProbe(ws).Start(false, [], Kit.ApiKey, "n");
        var conn = (await ws.NextDialAsync()).Conn!;
        await conn.NextAsync("subscribe");
        await conn.SendAsync("""
            {"event":"connection.error","payloadVersion":3,"data":{"code":"VALIDATION_FAILED","message":"m","details":[
              {"field":"a","issue":"the issue","constraints":{"a":"other"}},
              {"field":"b","constraints":{"x":"one","y":"two"}}]}}
            """);
        await Wait.ForAsync(() => probe.Done, "the terminal error");
        var error = Assert.IsType<ValidationFailedException>(probe.Terminal);
        Assert.Equal("the issue", error.Errors[0].Issue);
        Assert.Equal("one, two", error.Errors[1].Issue);
    }
}
