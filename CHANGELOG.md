# Changelog

## 2.1.0 (unreleased)

The stream takes the same filters as search. Only the renamed stream filters break; everything else is additive.

Breaking:

- `StreamParams` and `RawStreamParams`: `Language` (one string) is now `Languages` (a list, `["en"]` by default on the server, several languages are delivered live).
- `StreamParams` only: `ExcludeEmptyContent` is now `HasContent`. `RawStreamParams` never had `ExcludeEmptyContent` and takes no `HasContent` (raw is delivered before tagging).
- Why a minor release: since the server update for this release, the v3 stream rejects the old names with `VALIDATION_FAILED` (no aliases), so code with the old names fails at runtime on any SDK version. The typed parameters no longer have the old properties, so the compiler points at them.

Added:

- `StreamParams` takes all 19 filters of `SearchParams` (`Languages`, `HasContent`, `Roles`, `MinRelevance`, `Sectors`, `CompanyCountries`, `Exchanges`, `EventTypes`, `EventDirections`, `MinImportance` are new on the stream), with the same names and types. `RawStreamParams` takes the six raw filters (`Query`, `Sources`, `ExcludeSources`, `SourceTypes`, `ExcludeSourceTypes`, `Languages`). `false`, `0` and empty lists are set values and go out as given; a filter you do not set is not sent.
- `ClientNonce` on `StreamParams` and `RawStreamParams`: when set, that value goes out on every connection of the stream, reconnects and rotations included. Unset, the SDK makes one per connection, as before. An empty `ClientNonce` (`""`) is rejected locally with `FinlightValidationException`.
- Frame metadata on `StreamEvent`: `EventId`, `OccurredAt`, `PayloadVersion` and `ChangedFields`, each `null` when the frame does not have it.
- `FinlightConfig.MaxDedupeCacheSize` (10,000).

Changed:

- Dedupe runs on `eventId` (the same id a webhook delivery carries) instead of a hash of the payload. Each stream has its own cache, kept across reconnects and rotations and never shared with another stream. A frame without an `eventId` is delivered without dedupe.
- `DedupeCacheSize` defaults to 10,000 (was 1,000). A larger value is lowered to 10,000 and the client logs one warning. `0` turns dedupe off (it used to mean 1).
- `Languages = []` and `MinRelevance` outside 0 to 1 are now also rejected locally with `FinlightValidationException` on the stream and the raw stream, as search always did.
- `Errors[].Issue` of a rejected stream subscribe is the `issue` of the server detail; when the detail has none, the constraint texts are joined with `, ` (they were joined with `; `).

Contract: built and tested against the finlight API v3 contract kit 3.1.0-rc.2.

## 2.0.0

> **Breaking release.** 2.0.0 speaks only the finlight API v3 (REST `/v3`, WebSocket `payloadVersion` 3,
> v3 webhooks). Code written for 1.x does not compile unchanged. To stay on 1.x (API v2), pin
> `Version="[1.0.0,2.0.0)"`. 1.x gets no further releases. Migration guide:
> [docs.finlight.me](https://docs.finlight.me/migration/v2-to-v3) and the "Migrating from 1.x" section of the README.

Added:

- `FinlightClient` with `FinlightConfig` (all settings with defaults, `TimeProvider`, `ILoggerFactory`,
  your own `HttpClient` for REST and the WebSocket handshake).
- REST v3: `Articles.SearchAsync`, `Articles.SearchAllAsync` (frozen body, cursor walk, `MaxPages`),
  `Articles.GetAsync`, `Articles.GetByLinkAsync`, `Companies.SearchAsync`, `Companies.GetManyAsync`,
  `Companies.GetAsync` (your own ETag as `IfNoneMatch`, 304 returns `null`; `GetCacheInfo()` gives `Etag`
  and `CacheControl`), `Sources.ListAsync`. The company and source lookups cost 1 credit per request, like an
  article request; a 304 revalidation and errors cost 1 credit too. The SDK does not cache company records:
  to save credits, keep them yourself and do not call again within `max-age`.
- `SourceTypes` and `ExcludeSourceTypes` on `SearchParams` (search and `SearchAllAsync`), `StreamParams`
  and `RawStreamParams`, with the open vocabulary `SourceType` (`newswire`, `press_release`,
  `financial_media`, `general_media`, `aggregator`, `blog`, `government`). The stream frames carry them
  only when set; an unknown value ends the stream with `ValidationFailedException`, whose `Errors` carry
  `AllowedValues` like a REST validation error. `source.type` and
  `Source.Type` are `null` for unclassified sources.
- Models that tolerate new keys and old data: `Optional<T>` for keys that depend on the plan or
  `include` (absent, `null`, value), open vocabularies as `readonly record struct`s with `...Values`
  constants, raw JSON through `GetRawJson()`, strict `...Time` accessors, skipped entries per page.
- Errors: `FinlightException` with `Kind`; `FinlightApiException` with one subclass per problem code;
  `FinlightValidationException`, `FinlightNetworkException`, `FinlightTimeoutException`,
  `FinlightDecodeException`, `WebhookVerificationException`, `PreemptedException`.
- Retries: 5xx, network errors and timeouts with backoff; a burst 429 waits `Retry-After` (10 s without
  it) and retries once (`RetryOnBurst`); a monthly 429 fails at once. One `X-Request-Id` per call.
- Streams: `StreamAsync` and `RawStreamAsync` as `IAsyncEnumerable<StreamEvent>` with ping, watchdog,
  rotation, reconnects, duplicate filtering and hooks (`OnAdmitted`, `OnReconnect`, `OnError`,
  `OnQuotaWait`). An exhausted WebSocket quota retries every hour by default (`QuotaReconnect`).
  The 115-minute renewal survives the preempt of its own old connection under `Takeover`. A refused or
  failed renewal dial (for example a plan at its connection limit) closes the old connection, waits for
  its close and dials again at once without `OnError`; the usual wait applies only when that dial is
  refused too. The reconnect backoff starts over only after a pong or an article, not on
  `connection.admitted`.
  `FinlightClient.Dispose()` closes every stream of the client.
- The SDK's HTTP handlers never follow redirects, so the API key header cannot reach another host.
- Webhooks: `Webhooks.ConstructEvent` and `Webhooks.VerifySignature`; a correctly signed v2 body is a
  `WrongPayloadVersion` result, not an error.
- Every request sends `User-Agent: finlight-client-dotnet/<version>` and `x-client-version`.

Removed:

- Everything of API v1 and v2: `FetchArticlesAsync`, `FetchArticleByLinkAsync`, `GetSourcesAsync`,
  `GetArticlesParams`, the WebSocket clients, `FinlightWebhooks`, `FinlightBlockedException`, the
  closed enums and the global `JsonStringEnumConverter`.
- Pre-release only (contract kit 3.0.0-rc.6): the SDK's own company cache. `FinlightConfig.CompanyCacheSize`
  and `CacheInfo.NotModified` are gone; `Companies.GetAsync` sends `If-None-Match` only with your
  `IfNoneMatch` and never answers a 304 with a stored record.
