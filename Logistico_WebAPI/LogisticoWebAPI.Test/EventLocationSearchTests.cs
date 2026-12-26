using System.Net;
using LogisticoWebAPI.Backend.Services;
using Microsoft.Extensions.Options;

namespace LogisticoWebAPI.Test;

[TestClass]
public class EventLocationSearchTests
{
    private const string Valid = "[{\"display_name\":\"Estadio, Medellín, Colombia\",\"lat\":\"6.256\",\"lon\":\"-75.59\"}]";

    [TestMethod]
    public async Task ExplicitQueryIsEncodedIdentifiedAndNormalizedCacheAvoidsDuplicateRequests()
    {
        var handler = new Provider(Valid);
        using var service = Create(handler);
        var results = await service.SearchAsync("  calle # 23 & 45  ", default);
        Assert.AreEqual("Estadio, Medellín, Colombia", results.Single().Label);
        Assert.AreEqual(6.256, results.Single().Latitude);
        Assert.AreEqual(-75.59, results.Single().Longitude);
        StringAssert.Contains(handler.Requests.Single().Url, "q=calle%20%23%2023%20%26%2045&format=jsonv2&limit=5&accept-language=es");
        StringAssert.Contains(handler.Requests.Single().Agent, "LogisticoWebAPI/1.0");
        await service.SearchAsync("CALLE # 23 & 45", default);
        Assert.AreEqual(1, handler.Requests.Count);
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("ab")]
    [DataRow("   ")]
    public async Task InvalidQueryNeverCallsProvider(string query)
    {
        var handler = new Provider(Valid);
        using var service = Create(handler);
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => service.SearchAsync(query, default));
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => service.SearchAsync(new string('a', 101), default));
        Assert.AreEqual(0, handler.Requests.Count);
    }

    [DataTestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("[{\"lat\":\"0\",\"lon\":\"0\"}]")]
    [DataRow("[{\"display_name\":\"Bad\",\"lat\":0,\"lon\":0}]")]
    [DataRow("[{\"display_name\":\"Bad\",\"lat\":\"NaN\",\"lon\":\"0\"}]")]
    [DataRow("[{\"display_name\":\"Bad\",\"lat\":\"0\",\"lon\":\"Infinity\"}]")]
    [DataRow("[{\"display_name\":\"Bad\",\"lat\":\"91\",\"lon\":\"0\"}]")]
    [DataRow("[{\"display_name\":\"Bad\",\"lat\":\"0\",\"lon\":\"181\"}]")]
    [DataRow("[{\"display_name\":\"\",\"lat\":\"0\",\"lon\":\"0\"}]")]
    public async Task MalformedProviderDataIsRejectedAndNotCached(string json)
    {
        var handler = new Provider(json);
        using var service = Create(handler);
        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.SearchAsync("estadio", default));
        handler.Json = Valid;
        Assert.AreEqual(1, (await service.SearchAsync("estadio", default)).Count);
        Assert.AreEqual(2, handler.Requests.Count);
    }

    [TestMethod]
    public async Task ConcurrentDistinctQueriesAndFailuresKeepGlobalStartSpacingAndDuplicatesCoalesce()
    {
        var handler = new Provider(Valid) { FailFirst = true };
        using var service = Create(handler);
        var failed = service.SearchAsync("first", default);
        var second = service.SearchAsync("second", default);
        var duplicate = service.SearchAsync(" SECOND ", default);
        var third = service.SearchAsync("third", default);
        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => failed);
        await Task.WhenAll(second, duplicate, third);
        Assert.AreEqual(3, handler.Requests.Count);
        for (var i = 1; i < handler.Requests.Count; i++)
        {
            var elapsed = TimeProvider.System.GetElapsedTime(handler.Requests[i - 1].Start, handler.Requests[i].Start);
            Assert.IsTrue(elapsed >= TimeSpan.FromSeconds(1), $"Provider starts separated by {elapsed.Ticks} ticks ({elapsed.TotalMilliseconds:R} ms).");
        }
    }

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(250, false)]
    [DataRow(250, true)]
    public async Task FractionalWaitAndDispatchOverheadKeepStrictProviderSpacing(int dispatchMilliseconds, bool canceledSend)
    {
        var clock = new TimerClock();
        var handler = new Provider(Valid)
        {
            Clock = clock,
            BeforeRecord = () => clock.Advance(TimeSpan.FromMilliseconds(dispatchMilliseconds)),
            FailFirst = true,
            Timeout = canceledSend
        };
        using var service = new EventLocationSearch(new Clients(handler), new SearchOptions(), clock);
        if (canceledSend)
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => service.SearchAsync("first", default));
        else
            await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.SearchAsync("first", default));
        handler.Timeout = false;
        handler.BeforeRecord = null;
        clock.Advance(TimeSpan.FromTicks(5000)); // Half a millisecond, not a timer tick.
        var second = service.SearchAsync("second", default);
        using var cancellation = new CancellationTokenSource();
        var canceledInQueue = service.SearchAsync("canceled in queue", cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => canceledInQueue);
        var duplicate = service.SearchAsync(" SECOND ", default);
        await clock.CompleteAsync(Task.WhenAll(second, duplicate));
        Assert.AreEqual(1, second.Result.Count);
        Assert.AreSame(second.Result, duplicate.Result);
        await service.SearchAsync("second", default);
        Assert.AreEqual(2, handler.Requests.Count, "Failure consumes a slot; duplicates/cache hits do not.");
        var elapsed = clock.GetElapsedTime(handler.Requests[0].Start, handler.Requests[1].Start);
        Assert.IsTrue(elapsed >= TimeSpan.FromSeconds(1), $"Provider starts separated by {elapsed.Ticks} ticks ({elapsed.TotalMilliseconds:R} ms).");
        // The manually advanced half-ms plus a full rounded-up second: no extra slots consumed.
        Assert.AreEqual(TimeSpan.FromTicks(10005000), elapsed);
    }

    [TestMethod]
    public async Task EmptyResultsAreCachedAndQueuedCancellationDoesNotSendRequest()
    {
        var handler = new Provider("[]");
        using var service = Create(handler);
        Assert.AreEqual(0, (await service.SearchAsync("empty", default)).Count);
        await service.SearchAsync("EMPTY", default);
        using var cancellation = new CancellationTokenSource();
        var pending = service.SearchAsync("cancel", cancellation.Token);
        cancellation.Cancel();
        try { await pending; Assert.Fail("Expected cancellation"); } catch (OperationCanceledException) { }
        Assert.AreEqual(1, handler.Requests.Count);
    }

    [TestMethod]
    public async Task CacheIsBoundedExpiresAndProviderCanBeSwitchedWithoutUserUrl()
    {
        var clock = new AdvancingClock();
        var options = new SearchOptions();
        var handler = new Provider("[]");
        using var service = new EventLocationSearch(new Clients(handler), options, clock);
        for (var i = 0; i < 129; i++) { clock.Advance(TimeSpan.FromSeconds(2)); await service.SearchAsync("query " + i, default); }
        clock.Advance(TimeSpan.FromSeconds(2));
        await service.SearchAsync("query 0", default);
        Assert.AreEqual(130, handler.Requests.Count);
        clock.Advance(TimeSpan.FromMinutes(11));
        await service.SearchAsync("query 128", default);
        Assert.AreEqual(131, handler.Requests.Count);
        options.Value.BaseUrl = "https://alternate.example/search";
        clock.Advance(TimeSpan.FromSeconds(2));
        await service.SearchAsync("query 128", default);
        Assert.AreEqual("alternate.example", new Uri(handler.Requests.Last().Url).Host);
    }

    [TestMethod]
    public async Task ResultCountAndResponseSizeAreBoundedWhileQueryAndCoordinateBoundariesRemainValid()
    {
        const string point = "{\"display_name\":\"Entrada\",\"lat\":\"90\",\"lon\":\"-180\"}";
        var handler = new Provider("[" + string.Join(",", Enumerable.Repeat(point, 5)) + "]");
        var clock = new AdvancingClock();
        using var service = new EventLocationSearch(new Clients(handler), new SearchOptions(), clock);
        Assert.AreEqual(5, (await service.SearchAsync("abc", default)).Count);
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.AreEqual(5, (await service.SearchAsync(new string('a', 100), default)).Count);
        handler.Json = "[" + string.Join(",", Enumerable.Repeat(point, 6)) + "]";
        clock.Advance(TimeSpan.FromSeconds(2));
        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.SearchAsync("too many", default));
        handler.Json = new string('x', 65537);
        clock.Advance(TimeSpan.FromSeconds(2));
        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.SearchAsync("too large", default));
        Assert.AreEqual(4, handler.Requests.Count);
    }

    internal static EventLocationSearch Create(Provider handler) => new(new Clients(handler), new SearchOptions(), TimeProvider.System);
    internal sealed class Provider(string json) : HttpMessageHandler
    {
        public string Json = json;
        public bool FailFirst, Timeout;
        public HttpStatusCode? ErrorStatus;
        public TimeProvider Clock = TimeProvider.System;
        public Action? BeforeRecord;
        public List<(string Url, string Agent, long Start)> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            BeforeRecord?.Invoke();
            Requests.Add((request.RequestUri!.AbsoluteUri, request.Headers.UserAgent.ToString(), Clock.GetTimestamp()));
            if (Timeout) throw new TaskCanceledException();
            return Task.FromResult(new HttpResponseMessage(ErrorStatus ?? (FailFirst && Requests.Count == 1 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK))
                { Content = new StringContent(Json) });
        }
    }
    private sealed class Clients(Provider handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false);
    }
    private sealed class SearchOptions : IOptionsMonitor<EventLocationSearchOptions>
    {
        public EventLocationSearchOptions Value { get; } = new();
        public EventLocationSearchOptions CurrentValue => Value;
        public EventLocationSearchOptions Get(string? name) => Value;
        public IDisposable? OnChange(Action<EventLocationSearchOptions, string?> listener) => null;
    }
    // Exact manual one-shot timers: callbacks only run at their requested deadline.
    // Task.Delay on .NET 8 truncates fractional milliseconds before CreateTimer;
    // this clock does not manufacture early callbacks or advance HTTP timeouts.
    private sealed class TimerClock : TimeProvider
    {
        private long timestamp;
        private readonly List<ManualTimer> timers = [];
        private readonly System.Threading.Channels.Channel<ManualTimer> delays =
            global::System.Threading.Channels.Channel.CreateUnbounded<ManualTimer>();
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            lock (timers) timers.Add(timer);
            timer.Change(dueTime, period);
            return timer;
        }
        public void Advance(TimeSpan amount)
        {
            Interlocked.Add(ref timestamp, amount.Ticks);
            lock (timers)
            {
                foreach (var timer in timers.ToArray())
                    if (timer.Deadline is { } deadline && deadline <= GetTimestamp())
                    {
                        timer.Deadline = null;
                        timer.Callback(timer.State);
                    }
            }
        }
        public async Task CompleteAsync(Task operation)
        {
            using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            for (var i = 0; !operation.IsCompleted; i++)
            {
                Assert.IsTrue(i < 16, "Harness: operation did not finish within 16 timer deadlines.");
                var available = delays.Reader.WaitToReadAsync(watchdog.Token).AsTask();
                if (await Task.WhenAny(operation, available) == operation) break;
                await available;
                while (delays.Reader.TryRead(out var timer))
                {
                    lock (timers)
                        if (timer.Deadline is { } deadline)
                            Advance(TimeSpan.FromTicks(Math.Max(0, deadline - GetTimestamp())));
                }
            }
            await operation;
        }
        private sealed class ManualTimer(TimerClock clock, TimerCallback callback, object? state) : ITimer
        {
            public TimerCallback Callback { get; } = callback;
            public object? State { get; } = state;
            public long? Deadline;
            private bool disposed;
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (period != global::System.Threading.Timeout.InfiniteTimeSpan) throw new NotSupportedException("Only one-shot timers are used here.");
                lock (clock.timers)
                {
                    if (disposed) return false;
                    Deadline = dueTime == global::System.Threading.Timeout.InfiniteTimeSpan ? null : clock.GetTimestamp() + dueTime.Ticks;
                    if (Deadline.HasValue && dueTime < TimeSpan.FromSeconds(8)) clock.delays.Writer.TryWrite(this);
                    return true;
                }
            }
            public void Dispose() { lock (clock.timers) { disposed = true; Deadline = null; } }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
    private sealed class AdvancingClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public void Advance(TimeSpan amount) => timestamp += amount.Ticks;
    }
}
