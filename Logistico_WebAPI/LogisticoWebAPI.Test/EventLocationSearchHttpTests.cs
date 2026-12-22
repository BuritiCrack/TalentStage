using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using LogisticoWebAPI.Backend.Controllers;
using LogisticoWebAPI.Backend.Services;
using LogisticoWebAPI.Shared.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace LogisticoWebAPI.Test;

[TestClass]
public class EventLocationSearchHttpTests
{
    [TestMethod]
    public async Task EventPlaceEndpointRequiresJwtEventWriterRoleAndValidQueryBeforeProvider()
    {
        var provider = new EventLocationSearchTests.Provider("[{\"display_name\":\"Estadio, Medellín\",\"lat\":\"6.2\",\"lon\":\"-75.5\"}]");
        using var search = EventLocationSearchTests.Create(provider);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IEventLocationSearch>(search);
        builder.Services.AddControllers().AddApplicationPart(typeof(EventLocationsController).Assembly);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(new string('k', 64)));
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = false, ValidateAudience = false, ValidateLifetime = true,
                ValidateIssuerSigningKey = true, IssuerSigningKey = key
            });
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string route = "/api/events/locations/search?query=estadio";
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync(route)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync(route)).StatusCode);
        void SignIn(string role)
        {
            var token = new JwtSecurityToken(claims: [new Claim(ClaimTypes.Role, role)],
                expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        }
        foreach (var role in new[] { "User", "Coordinator" })
        {
            SignIn(role);
            Assert.AreEqual(HttpStatusCode.Forbidden, (await client.GetAsync(route)).StatusCode);
        }
        SignIn("Admin");
        foreach (var query in new[] { "", "ab", new string('a', 101) })
            Assert.AreEqual(HttpStatusCode.BadRequest, (await client.GetAsync("/api/events/locations/search?query=" + query)).StatusCode);
        Assert.AreEqual(0, provider.Requests.Count);
        foreach (var role in new[] { "Admin", "SuperAdmin" })
        {
            SignIn(role);
            using var response = await client.GetAsync(route);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            var result = (await response.Content.ReadFromJsonAsync<List<EventLocationResultDTO>>())!.Single();
            Assert.AreEqual("Estadio, Medellín", result.Label);
            Assert.AreEqual(6.2, result.Latitude); Assert.AreEqual(-75.5, result.Longitude);
        }
        Assert.AreEqual(1, provider.Requests.Count);
        provider.Json = "[{\"display_name\":\"Bad\",\"lat\":\"NaN\",\"lon\":\"0\"}]";
        using var malformed = await client.GetAsync(route + "2");
        Assert.AreEqual(HttpStatusCode.BadGateway, malformed.StatusCode);
        StringAssert.Contains(await malformed.Content.ReadAsStringAsync(), "Conserva el lugar escrito");
        provider.FailFirst = false;
        provider.Json = "broken";
        Assert.AreEqual(HttpStatusCode.BadGateway, (await client.GetAsync(route + "3")).StatusCode);
        provider.ErrorStatus = HttpStatusCode.TooManyRequests;
        Assert.AreEqual(HttpStatusCode.BadGateway, (await client.GetAsync(route + "4")).StatusCode);
        provider.ErrorStatus = null;
        provider.Timeout = true;
        using var timeout = await client.GetAsync(route + "5");
        Assert.AreEqual(HttpStatusCode.GatewayTimeout, timeout.StatusCode);
        StringAssert.Contains(await timeout.Content.ReadAsStringAsync(), "tiempo de espera");
        await app.StopAsync();
    }
}
