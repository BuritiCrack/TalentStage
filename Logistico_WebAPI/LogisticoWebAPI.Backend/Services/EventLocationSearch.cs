using System.Globalization;
using System.Text.Json;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.Extensions.Options;

namespace LogisticoWebAPI.Backend.Services;

// Register once per process: the gate/cache must never be scoped to a request or user.
public sealed class EventLocationSearch(IHttpClientFactory clients, IOptionsMonitor<EventLocationSearchOptions> options,
    TimeProvider clock) : IEventLocationSearch, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, CacheEntry> cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object cacheLock = new();
    private long? lastAttemptCompleted;
    private sealed record CacheEntry(long Created, IReadOnlyList<EventLocationResultDTO> Results);

    public async Task<IReadOnlyList<EventLocationResultDTO>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        query = query?.Trim() ?? "";
        if (query.Length is < 3 or > 100) throw new ArgumentException("Escribe un lugar o dirección de entre 3 y 100 caracteres.");
        cancellationToken.ThrowIfCancellationRequested();
        var baseUrl = options.CurrentValue.BaseUrl;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var provider) || provider.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(provider.UserInfo) || !string.IsNullOrEmpty(provider.Query) || !string.IsNullOrEmpty(provider.Fragment))
            throw new HttpRequestException("Invalid trusted search provider configuration.");
        var key = provider.AbsoluteUri + "|" + query;
        if (Cached(key) is { } cached) return cached;
        await gate.WaitAsync(cancellationToken);
        var attempted = false;
        try
        {
            if (Cached(key) is { } duplicate) return duplicate;
            // Completion is no earlier than the actual outbound start, unlike a pre-dispatch
            // timestamp. Conservatively cool down after every attempt, including failure/cancellation.
            if (lastAttemptCompleted is { } completed)
            {
                TimeSpan remaining;
                while ((remaining = TimeSpan.FromSeconds(1) - clock.GetElapsedTime(completed)) > TimeSpan.Zero)
                {
                    // .NET 8 delays truncate fractional milliseconds. Round up to avoid zero-delay
                    // spinning, and recheck the monotonic deadline rather than trusting a timer wakeup.
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)), clock, cancellationToken);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8), clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            using var client = clients.CreateClient("EventLocationSearch");
            using var request = new HttpRequestMessage(HttpMethod.Get,
                provider.AbsoluteUri + "?q=" + Uri.EscapeDataString(query) + "&format=jsonv2&limit=5&accept-language=es");
            request.Headers.UserAgent.ParseAdd("LogisticoWebAPI/1.0 (event-place-search)");
            request.Headers.Accept.ParseAdd("application/json");
            attempted = true;
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            int count;
            while ((count = await stream.ReadAsync(chunk, linked.Token)) != 0)
            {
                if (buffer.Length + count > 65536) throw new HttpRequestException("Search response too large.");
                buffer.Write(chunk, 0, count);
            }
            var results = Parse(buffer.ToArray());
            cancellationToken.ThrowIfCancellationRequested();
            lock (cacheLock)
            {
                if (cache.Count >= 128) cache.Remove(cache.MinBy(entry => entry.Value.Created).Key);
                cache[key] = new CacheEntry(clock.GetTimestamp(), results);
            }
            return results;
        }
        finally
        {
            if (attempted) lastAttemptCompleted = clock.GetTimestamp();
            gate.Release();
        }
    }

    private IReadOnlyList<EventLocationResultDTO>? Cached(string key)
    {
        lock (cacheLock)
        {
            if (!cache.TryGetValue(key, out var entry)) return null;
            if (clock.GetElapsedTime(entry.Created) < TimeSpan.FromMinutes(10)) return entry.Results;
            cache.Remove(key);
            return null;
        }
    }

    private static IReadOnlyList<EventLocationResultDTO> Parse(byte[] bytes)
    {
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            if (json.RootElement.ValueKind != JsonValueKind.Array || json.RootElement.GetArrayLength() > 5)
                throw new JsonException();
            var results = new List<EventLocationResultDTO>();
            foreach (var item in json.RootElement.EnumerateArray())
            {
                var label = item.GetProperty("display_name").GetString()?.Trim();
                if (string.IsNullOrEmpty(label) || label.Length > 1000 ||
                    !double.TryParse(item.GetProperty("lat").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                    !double.TryParse(item.GetProperty("lon").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon) ||
                    !double.IsFinite(lat) || !double.IsFinite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
                    throw new JsonException();
                results.Add(new EventLocationResultDTO(label, lat, lon));
            }
            return results.AsReadOnly();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new HttpRequestException("Invalid search provider response.");
        }
    }

    public void Dispose() => gate.Dispose();
}
