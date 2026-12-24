using System.Net;
using System.Security.Claims;
using Blazored.Modal;
using Blazored.Modal.Services;
using LogisticoWebAPI.Frontend.Layout;
using LogisticoWebAPI.Frontend.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Test;

[TestClass]
public class ElectricStageShellTests
{
    [DataTestMethod]
    [DataRow("User", "Mi Credencial|Eventos|Mis Postulaciones|Cerrar Sesión", "/mycredential|/events|/myapplications|Logout")]
    [DataRow("Coordinator", "Mi Credencial|Eventos|Mis Postulaciones|Cerrar Sesión", "/mycredential|/events|/myapplications|Logout")]
    [DataRow("Admin", "Eventos|Usuarios|Cerrar Sesión", "/events|/users|Logout")]
    [DataRow("SuperAdmin", "Eventos|Usuarios|Cerrar Sesión", "/events|/users|Logout")]
    [DataRow("Other", "Cerrar Sesión", "Logout")]
    public async Task NavigationPreservesRoleLabelsRoutesAndCurrentPage(string role, string labels, string routes)
    {
        await AdministrationUiHarness.WithAsync<NavMenu>(new(), [], (markup, _) =>
        {
            var html = markup();
            var links = Links(html);
            CollectionAssert.AreEqual(new[] { "TalentStage", "Inicio" }.Concat(labels.Split('|')).ToArray(), links.Select(x => x.Label).ToArray());
            CollectionAssert.AreEqual(new[] { "", "/" }.Concat(routes.Split('|')).ToArray(), links.Select(x => x.Href).ToArray());
            Assert.AreEqual(1, Count(html, "<nav "));
            StringAssert.Contains(html, "aria-label=\"Principal\"");
            Assert.AreEqual(routes.Contains("/events"), html.Contains("aria-current=\"page\""));
            Assert.IsFalse(html.Contains("role=\"menu"));
            Assert.IsFalse(html.Contains("<dialog"));
            StringAssert.Contains(html, "aria-controls=\"stage-drawer\"");
            StringAssert.Contains(html, "aria-expanded=\"false\"");
            return Task.CompletedTask;
        }, role);
    }

    [TestMethod]
    public async Task AnonymousShellHasOneFocusableMainSkipLinkAndOriginalPublicLinks()
    {
        var html = await RenderAsync(typeof(MainLayout), new() { ["Body"] = (RenderFragment)(b => b.AddContent(0, "Body sentinel")) });
        Assert.AreEqual(1, Count(html, "<main "));
        StringAssert.Contains(html, "href=\"#stage-main\"");
        StringAssert.Contains(html, "id=\"stage-main\" tabindex=\"-1\"");
        StringAssert.Contains(html, "Body sentinel");
        StringAssert.Contains(html, "<header");
        var links = Links(html);
        CollectionAssert.AreEqual(new[] { "#stage-main", "", "/", "Register", "https://learn.microsoft.com/aspnet/core/" }, links.Select(x => x.Href).ToArray());
        StringAssert.Contains(html, "Registro");
        StringAssert.Contains(html, "Iniciar Sesión</button>");
        StringAssert.Contains(html, "Acerca de");
        Assert.IsFalse(html.Contains("Cerrar Sesión"));
        Assert.IsFalse(html.Contains("Editar perfil"));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("https://example.test/avatar.png")]
    public async Task ProfilePreservesFirstNameEditLinkAndPhotoClaim(string? photo)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "actor@example.test"), new("FirstName", "Ana") };
        if (photo is not null) claims.Add(new("Photo", photo));
        var html = await RenderAsync(typeof(AuthLinks), [], new ClaimsPrincipal(new ClaimsIdentity(claims, "test")));
        StringAssert.Contains(html, "Hola, Ana");
        var link = Links(html).Single();
        Assert.AreEqual("EditUser", link.Href);
        Assert.AreEqual("Editar perfil", link.Label);
        Assert.AreEqual(photo is not null, html.Contains("<img"));
        if (photo is not null)
        {
            StringAssert.Contains(html, $"src=\"{photo}\"");
            StringAssert.Contains(html, "alt=\"Foto de perfil de actor@example.test\"");
            StringAssert.Contains(html, "avatar-fallback");
        }
        else StringAssert.Contains(html, "avatar-default");
        Assert.IsFalse(html.Contains("Registro"));
        Assert.IsFalse(html.Contains("Iniciar Sesión"));
    }

    internal static ServiceProvider Services(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection().AddLogging().AddAuthorizationCore()
            .AddBlazoredModal().AddSingleton<NavigationManager, AdministrationNavigation>()
            .AddSingleton<IJSRuntime, AdministrationJavaScript>();
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    internal static async Task<string> RenderAsync(Type type, Dictionary<string, object?> parameters, ClaimsPrincipal? user = null)
    {
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<ElectricStageHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["ContentType"] = type, ["Parameters"] = parameters,
                ["User"] = user ?? new ClaimsPrincipal(new ClaimsIdentity()), ["Modal"] = services.GetRequiredService<IModalService>()
            }));
            return WebUtility.HtmlDecode(root.ToHtmlString());
        });
    }

    private static int Count(string html, string value) => html.Split(value).Length - 1;
    private static (string Href, string Label)[] Links(string html) => System.Text.RegularExpressions.Regex.Matches(html, "<a\\b[^>]*href(?:=\"([^\"]*)\")?(?=[\\s>])[^>]*>(.*?)</a>", System.Text.RegularExpressions.RegexOptions.Singleline)
        .Select(m => (m.Groups[1].Value, System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(m.Groups[2].Value, "<[^>]*>", ""), @"\s+", " ").Trim())).ToArray();
}

public sealed class ElectricStageHost : ComponentBase
{
    [Parameter] public Type ContentType { get; set; } = null!;
    [Parameter] public Dictionary<string, object?> Parameters { get; set; } = [];
    [Parameter] public ClaimsPrincipal User { get; set; } = null!;
    [Parameter] public IModalService Modal { get; set; } = null!;
    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenComponent<CascadingValue<Task<AuthenticationState>>>(0);
        b.AddAttribute(1, "Value", Task.FromResult(new AuthenticationState(User)));
        b.AddAttribute(2, "ChildContent", (RenderFragment)(auth =>
        {
            auth.OpenComponent<CascadingValue<IModalService>>(0);
            auth.AddAttribute(1, "Value", Modal);
            auth.AddAttribute(2, "ChildContent", (RenderFragment)(child =>
            {
                child.OpenComponent<DynamicComponent>(0);
                child.AddAttribute(1, "Type", ContentType);
                child.AddAttribute(2, "Parameters", Parameters);
                child.CloseComponent();
            }));
            auth.CloseComponent();
        }));
        b.CloseComponent();
    }
}
