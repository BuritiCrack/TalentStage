using System.Xml.Linq;
using LogisticoWebAPI.Frontend.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LogisticoWebAPI.Test;

[TestClass]
public class ElectricStageComponentTests
{
    [DataTestMethod]
    [DataRow("Aceptado")]
    [DataRow("Pendiente de confirmación con un texto largo")]
    [DataRow("<script>alert(1)</script> & \"estado\"")]
    public async Task StatusPill_RendersCallerTextAsNoninteractiveEscapedContent(string text)
    {
        // Arrange / Act
        var element = await RenderAsync("StatusPill", new() { ["Text"] = text });

        // Assert
        Assert.AreEqual("span", element.Name.LocalName);
        Assert.AreEqual(text, element.Value);
        Assert.IsFalse(element.HasElements, "Caller text must not become markup.");
        HasClasses(element, "tw:rounded-full", "tw:bg-brand-50", "tw:text-brand-700",
            "tw:font-sans", "tw:text-sm", "tw:leading-[1.5]", "tw:wrap-anywhere", "tw:max-w-full");
        AssertPassive(element);
    }

    [TestMethod]
    public async Task EmptyState_RendersEscapedHeadingAndDescriptionWithoutActionOrLiveRegion()
    {
        // Arrange
        const string title = "<b>Sin resultados</b> & más";
        const string description = "<script>no()</script> https://example.test/";

        // Act
        var element = await RenderAsync("EmptyState", new() { ["Title"] = title, ["Description"] = description });

        // Assert
        HasClasses(element, "tw:rounded-2xl", "tw:bg-surface", "tw:text-ink", "tw:font-sans", "tw:wrap-anywhere");
        var heading = element.Element("h2")!;
        Assert.IsNotNull(heading);
        Assert.AreEqual(title, heading.Value);
        Assert.IsFalse(heading.HasElements);
        HasClasses(heading, "tw:font-display", "tw:text-xl!", "tw:leading-[1.3]!", "tw:m-0!");
        var paragraph = element.Element("p")!;
        Assert.IsNotNull(paragraph);
        Assert.AreEqual(description, paragraph.Value);
        Assert.IsFalse(paragraph.HasElements);
        HasClasses(paragraph, "tw:text-ink-muted", "tw:text-base", "tw:leading-[1.5]", "tw:max-w-prose");
        CollectionAssert.AreEqual(new[] { "h2", "p" }, element.Elements().Select(x => x.Name.LocalName).ToArray());
        Assert.IsFalse(element.Descendants("h1").Any());
        AssertPassive(element);
    }

    [TestMethod]
    public async Task EmptyState_OptionalActionPreservesCallerMarkupAndAccessibleButton()
    {
        // Arrange
        RenderFragment action = builder =>
        {
            builder.OpenElement(0, "button");
            builder.AddAttribute(1, "type", "button");
            builder.AddAttribute(2, "class", "tw:rounded-xl");
            builder.AddContent(3, "Reintentar & continuar");
            builder.CloseElement();
        };

        // Act
        var element = await RenderAsync("EmptyState", new()
        {
            ["Title"] = "Sin resultados", ["Description"] = "Prueba otra búsqueda.", ["Action"] = action
        });

        // Assert
        var button = element.Descendants("button").Single();
        Assert.AreEqual("button", (string?)button.Attribute("type"));
        Assert.AreEqual("Reintentar & continuar", button.Value);
        HasClasses(button, "tw:rounded-xl");
        Assert.IsNull(button.Attribute("aria-hidden"));
        Assert.IsNull(button.Attribute("tabindex"));
        Assert.IsFalse(button.Ancestors().Any(x => (string?)x.Attribute("aria-hidden") == "true"));
        Assert.AreEqual("Sin resultados", element.Element("h2")!.Value);
        Assert.AreEqual("Prueba otra búsqueda.", element.Element("p")!.Value);
    }

    [DataTestMethod]
    [DataRow(null, "Cargando contenido")]
    [DataRow("Cargando <eventos> & \"equipos\"", "Cargando <eventos> & \"equipos\"")]
    public async Task SkeletonCard_IsNamedIndeterminatePassiveAndStatic(string? loadingText, string expectedName)
    {
        // Arrange
        var parameters = new Dictionary<string, object?>();
        if (loadingText is not null) parameters["LoadingText"] = loadingText;

        // Act
        var element = await RenderAsync("SkeletonCard", parameters);

        // Assert
        Assert.AreEqual("progressbar", (string?)element.Attribute("role"));
        Assert.AreEqual(expectedName, (string?)element.Attribute("aria-label"));
        Assert.IsNull(element.Attribute("aria-valuenow"), "No fabricated numeric progress.");
        Assert.IsNull(element.Attribute("aria-valuemin"));
        Assert.IsNull(element.Attribute("aria-valuemax"));
        HasClasses(element, "tw:rounded-2xl", "tw:bg-surface");
        var visuals = element.Elements().Single();
        Assert.AreEqual("true", (string?)visuals.Attribute("aria-hidden"));
        Assert.AreEqual(3, visuals.Elements().Count());
        Assert.IsTrue(visuals.Elements().All(x => x.Name.LocalName == "div" && !x.HasElements && x.Value == ""));
        Assert.AreEqual("", element.Value.Trim());
        AssertPassive(element, "progressbar");
        foreach (var node in element.DescendantsAndSelf())
        {
            Assert.IsNull(node.Attribute("style"));
            Assert.IsFalse(((string?)node.Attribute("class") ?? "").Contains("animate-"),
                "Static placeholders respect reduced motion without animation overrides.");
        }
    }

    private static void HasClasses(XElement element, params string[] expected)
    {
        var classes = ((string?)element.Attribute("class") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in expected) CollectionAssert.Contains(classes, name);
    }

    private static void AssertPassive(XElement element, string? allowedRole = null)
    {
        foreach (var node in element.DescendantsAndSelf())
        {
            Assert.IsFalse(new[] { "a", "button", "input", "select", "textarea" }.Contains(node.Name.LocalName));
            Assert.IsNull(node.Attribute("tabindex"));
            Assert.IsNull(node.Attribute("contenteditable"));
            Assert.IsNull(node.Attribute("aria-live"));
            Assert.IsFalse(node.Attributes().Any(x => x.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)));
            if (node == element) Assert.AreEqual(allowedRole, (string?)node.Attribute("role"));
            else Assert.IsNull(node.Attribute("role"));
        }
    }

    private static async Task<XElement> RenderAsync(string component, Dictionary<string, object?> parameters)
    {
        // Resolve the public component so RED can report absent components as executable failures.
        var type = typeof(MainLayout).Assembly.GetType($"LogisticoWebAPI.Frontend.Shared.UI.{component}");
        Assert.IsNotNull(type, $"Missing reusable component: {component}");
        await using var services = ElectricStageShellTests.Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync(type, ParameterView.FromDictionary(parameters));
            return XElement.Parse(root.ToHtmlString());
        });
    }
}
