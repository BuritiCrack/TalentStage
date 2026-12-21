using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using LogisticoWebAPI.Backend.Controllers;
using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Backend.Helpers;
using LogisticoWebAPI.Backend.Repositories.Implementations;
using LogisticoWebAPI.Backend.Repositories.Interfaces;
using LogisticoWebAPI.Backend.UnitsOfWork.Implementations;
using LogisticoWebAPI.Backend.UnitsOfWork.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace LogisticoWebAPI.Test;

[TestClass]
public class EventLocationTests
{
    [DataTestMethod]
    [DataRow("/full")]
    [DataRow("")]
    public async Task AddressOnlyCreateAndUpdatePreserveExistingFields(string route)
    {
        await using var api = await Api.CreateAsync();
        var payload = Payload();

        var saved = await api.WriteAsync(HttpMethod.Post, route, payload);
        AssertCoordinates(saved, null, null);
        AssertFields(payload, saved, route);
        var id = saved["id"]!.GetValue<int>();
        payload["id"] = id;
        payload["createdAt"] = saved["createdAt"]!.DeepClone();
        payload["name"] = "Updated event";
        payload["place"] = "Updated address";
        payload["description"] = "Updated description";
        payload["mealType"] = "Dinner";
        payload["payment"] = 321.25m;
        payload["startDate"] = "2030-02-01T08:00:00";
        payload["endDate"] = "2030-02-01T18:00:00";
        payload["paymentDate"] = "2030-02-02T00:00:00";
        // Full update accepts an unchanged stored photo URL without decoding it.
        payload["photo"] = saved["photo"]?.DeepClone();

        var updated = await api.WriteAsync(HttpMethod.Put, route, payload);

        AssertCoordinates(updated, null, null);
        AssertFields(payload, updated, route);
        Assert.AreEqual(saved["createdAt"]!.ToJsonString(), updated["createdAt"]!.ToJsonString());
        Assert.AreEqual(updated.ToJsonString(), (await api.ReadAsync(id)).ToJsonString());
    }

    [DataTestMethod]
    [DataRow("/full", 4.60971, -74.08175)]
    [DataRow("/full", -90.0, -180.0)]
    [DataRow("/full", 90.0, 180.0)]
    [DataRow("/full", 0.0, 0.0)]
    [DataRow("", 4.60971, -74.08175)]
    [DataRow("", -90.0, -180.0)]
    [DataRow("", 90.0, 180.0)]
    [DataRow("", 0.0, 0.0)]
    public async Task CoordinatesRoundTripUpdateAndClear(string route, double latitude, double longitude)
    {
        await using var api = await Api.CreateAsync();
        var payload = Payload();
        payload["latitude"] = latitude;
        payload["longitude"] = longitude;

        var saved = await api.WriteAsync(HttpMethod.Post, route, payload);

        AssertCoordinates(saved, latitude, longitude);
        AssertFields(payload, saved, route);
        var id = saved["id"]!.GetValue<int>();
        AssertCoordinates(await api.ReadAsync(id), latitude, longitude);
        foreach (var readRoute in new[] { "/api/events", "/api/events/full" })
        {
            using var response = await api.Client.GetAsync(readRoute);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            var rows = (await response.Content.ReadFromJsonAsync<JsonArray>())!;
            Assert.AreEqual(1, rows.Count);
            AssertCoordinates(rows.Single()!.AsObject(), latitude, longitude);
        }
        payload["id"] = id;
        payload["photo"] = saved["photo"]?.DeepClone();
        payload["latitude"] = -latitude;
        payload["longitude"] = -longitude;
        var updated = await api.WriteAsync(HttpMethod.Put, route, payload);
        AssertCoordinates(updated, -latitude, -longitude);
        AssertFields(payload, updated, route);
        AssertCoordinates(await api.ReadAsync(id), -latitude, -longitude);

        payload["latitude"] = null;
        payload["longitude"] = null;
        var cleared = await api.WriteAsync(HttpMethod.Put, route, payload);
        AssertCoordinates(cleared, null, null);
        AssertFields(payload, cleared, route);
        AssertCoordinates(await api.ReadAsync(id), null, null);
    }

    public static IEnumerable<object[]> RejectedInputs()
    {
        foreach (var route in new[] { "/full", "" })
        foreach (var pair in new[]
        {
            ("1", "null"), ("null", "1"), ("90.00001", "0"), ("-90.00001", "0"),
            ("0", "180.00001"), ("0", "-180.00001"),
            ("NaN", "0"), ("Infinity", "0"), ("-Infinity", "0"),
            ("0", "NaN"), ("0", "Infinity"), ("0", "-Infinity"),
            ("\"NaN\"", "0"), ("0", "\"Infinity\""), ("1e400", "0"), ("0", "-1e400")
        })
            yield return new object[] { route, pair.Item1, pair.Item2 };
    }

    [DataTestMethod]
    [DynamicData(nameof(RejectedInputs), DynamicDataSourceType.Method)]
    public async Task InvalidCoordinatesRejectCreateAndUpdateWithoutChangingSavedEvent(string route, string latitude, string longitude)
    {
        await using var api = await Api.CreateAsync();
        var payload = Payload();
        payload["latitude"] = 12.5;
        payload["longitude"] = -34.5;
        var saved = await api.WriteAsync(HttpMethod.Post, route, payload);
        var id = saved["id"]!.GetValue<int>();
        AssertCoordinates(await api.ReadAsync(id), 12.5, -34.5);
        var before = (await api.ReadAsync(id)).ToJsonString();
        var listBefore = await api.Client.GetStringAsync("/api/events/full");
        payload.Remove("latitude");
        payload.Remove("longitude");

        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put })
        {
            payload["id"] = method == HttpMethod.Put ? id : 0;
            payload["name"] = "Rejected replacement";
            payload["place"] = "Must not be saved";
            var json = payload.ToJsonString().TrimEnd('}') + $",\"latitude\":{latitude},\"longitude\":{longitude}}}";
            using var request = new HttpRequestMessage(method, "/api/events" + route)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            using var response = await api.Client.SendAsync(request);

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, json);
            var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
            Assert.AreEqual(400, problem["status"]!.GetValue<int>());
            Assert.IsTrue(problem["errors"]!.AsObject().Count > 0);
            if ((double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) && double.IsFinite(lat) &&
                 double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon) && double.IsFinite(lon)) ||
                latitude == "null" || longitude == "null")
            {
                var errors = problem["errors"]!.AsObject();
                Assert.AreEqual("Las coordenadas deben incluir latitud y longitud finitas entre -90 y 90, y -180 y 180, respectivamente.",
                    errors["Latitude"]![0]!.GetValue<string>());
                Assert.AreEqual(errors["Latitude"]!.ToJsonString(), errors["Longitude"]!.ToJsonString());
            }
            Assert.AreEqual(before, (await api.ReadAsync(id)).ToJsonString());
            Assert.AreEqual(listBefore, await api.Client.GetStringAsync("/api/events/full"));
        }
    }

    [DataTestMethod]
    [DataRow("/full")]
    [DataRow("")]
    public async Task CoordinatesDoNotReplaceRequiredAddress(string route)
    {
        await using var api = await Api.CreateAsync();
        var payload = Payload();
        var saved = await api.WriteAsync(HttpMethod.Post, route, payload);
        var id = saved["id"]!.GetValue<int>();
        var before = (await api.ReadAsync(id)).ToJsonString();
        var listBefore = await api.Client.GetStringAsync("/api/events/full");
        payload["latitude"] = 0;
        payload["longitude"] = 0;
        payload["place"] = "";
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put })
        {
            payload["id"] = method == HttpMethod.Put ? id : 0;
            using var request = new HttpRequestMessage(method, "/api/events" + route) { Content = JsonContent.Create(payload) };

            using var response = await api.Client.SendAsync(request);

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
            Assert.AreEqual(400, problem["status"]!.GetValue<int>());
            Assert.AreEqual("El campo Lugar del Evento es obligatorio.", problem["errors"]!["Place"]![0]!.GetValue<string>());
            Assert.AreEqual(before, (await api.ReadAsync(id)).ToJsonString());
            Assert.AreEqual(listBefore, await api.Client.GetStringAsync("/api/events/full"));
        }
    }

    private static JsonObject Payload() => new()
    {
        ["name"] = "Location event", ["description"] = "Original description", ["place"] = "Written address",
        ["startDate"] = "2030-01-01T08:00:00", ["endDate"] = "2030-01-01T18:00:00",
        ["paymentDate"] = "2030-01-02T00:00:00", ["mealType"] = "Lunch", ["payment"] = 123.50m,
        ["photo"] = Convert.ToBase64String(new byte[] { 1, 2, 3 })
    };

    private static void AssertCoordinates(JsonObject value, double? latitude, double? longitude)
    {
        Assert.IsTrue(value.ContainsKey("latitude"));
        Assert.IsTrue(value.ContainsKey("longitude"));
        Assert.AreEqual(latitude, value["latitude"]?.GetValue<double>());
        Assert.AreEqual(longitude, value["longitude"]?.GetValue<double>());
    }

    private static void AssertFields(JsonObject expected, JsonObject actual, string route)
    {
        foreach (var field in new[] { "name", "description", "place", "startDate", "endDate", "paymentDate", "mealType" })
            Assert.AreEqual(expected[field]!.GetValue<string>(), actual[field]!.GetValue<string>(), field);
        Assert.AreEqual(expected["payment"]!.GetValue<decimal>(), actual["payment"]!.GetValue<decimal>());
        Assert.IsTrue(actual["id"]!.GetValue<int>() > 0);
        Assert.IsNotNull(actual["createdAt"]);
        Assert.AreEqual(0, actual["numberOfParticipants"]!.GetValue<int>());
        Assert.AreEqual(route == "/full" && expected["photo"]!.GetValue<string>() == "AQID" ? "https://example.test/event.jpg" : expected["photo"]!.GetValue<string>(),
            actual["photo"]!.GetValue<string>());
    }

    private sealed class Api(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public static async Task<Api> CreateAsync()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", Args = [] });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var database = Guid.NewGuid().ToString("N");
            builder.Services.AddDbContext<DataContext>(options => options.UseInMemoryDatabase(database));
            builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
            builder.Services.AddScoped(typeof(IGenericUnitOfWork<>), typeof(GenericUnitOfWork<>));
            builder.Services.AddScoped<IEventsRepository, EventsRepository>();
            builder.Services.AddScoped<IEventsUnitOfWork, EventsUnitOfWork>();
            builder.Services.AddSingleton<IFileStorage, MemoryFileStorage>();
            builder.Services.AddControllers().AddApplicationPart(typeof(EventsController).Assembly);
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")));
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = "event-location-test", ValidateAudience = true,
                    ValidAudience = "event-location-test", ValidateLifetime = true,
                    ValidateIssuerSigningKey = true, IssuerSigningKey = key
                });
            builder.Services.AddAuthorization();
            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            var token = new JwtSecurityToken("event-location-test", "event-location-test",
                new[] { new Claim(ClaimTypes.Name, "admin@example.test") }, expires: DateTime.UtcNow.AddMinutes(5),
                signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
            return new Api(app, client);
        }

        public async Task<JsonObject> WriteAsync(HttpMethod method, string route, JsonObject payload)
        {
            using var request = new HttpRequestMessage(method, "/api/events" + route) { Content = JsonContent.Create(payload) };
            using var response = await Client.SendAsync(request);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }

        public async Task<JsonObject> ReadAsync(int id)
        {
            using var response = await Client.GetAsync($"/api/events/{id}");
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private sealed class MemoryFileStorage : IFileStorage
    {
        public Task<string> SaveFileAsync(byte[] content, string extention, string containerName)
            => Task.FromResult("https://example.test/event.jpg");
        public Task RemoveFileAsync(string path, string containerName) => throw new AssertFailedException("Unexpected file removal.");
    }
}
