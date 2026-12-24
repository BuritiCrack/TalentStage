using System.Security.Claims;
using System.Reflection;
using LogisticoWebAPI.Frontend.Pages.Auth;
using Blazored.Modal.Services;
using LogisticoWebAPI.Frontend.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using LogisticoWebAPI.Frontend.Layout;

namespace LogisticoWebAPI.Test;

[TestClass]
public class ElectricStageNavigationTests
{
    [TestMethod]
    public async Task PublicRouteChangeUpdatesCurrentPageClosesDrawerAndDisposalReleasesInterop()
    {
        var navigation = new ShellNavigation();
        var script = new DrawerRuntime();
        await using var services = ElectricStageShellTests.Services(s => s
            .AddSingleton<NavigationManager>(navigation).AddSingleton<IJSRuntime>(script));
        var renderer = new LoginRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await using (renderer)
        {
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "test"));
                await renderer.StartAsync(services.GetRequiredService<IModalService>(), typeof(NavMenu), user);
                Assert.IsTrue(script.Module.Mounted);
                CollectionAssert.AreEqual(new[] { "/" }, renderer.ActiveHrefs());
                script.Controller.Open = true;
                navigation.NavigateTo("/users");
                Assert.IsFalse(script.Controller.Open);
                CollectionAssert.AreEqual(new[] { "/users" }, renderer.ActiveHrefs());
            });
        }
        Assert.IsTrue(script.Controller.Disposed);
        Assert.IsTrue(script.Module.Disposed);
        // An event after disposal must not call the detached controller.
        script.Controller.Open = true;
        navigation.NavigateTo("/events");
        Assert.IsTrue(script.Controller.Open);
    }

    [TestMethod]
    public async Task AnonymousLoginIsNativeButtonAndRenderedActivationShowsExistingModal()
    {
        await using var services = ElectricStageShellTests.Services();
        var modal = DispatchProxy.Create<IModalService, ObservedModal>();
        var observed = (ObservedModal)(object)modal;
        observed.Target = services.GetRequiredService<IModalService>();
        await using var renderer = new LoginRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.StartAsync(modal);
            Assert.AreEqual(0, observed.Shown.Count);
            await renderer.ActivateLoginAsync();
            CollectionAssert.AreEqual(new[] { typeof(Login) }, observed.Shown.ToArray());
        });
    }
}

public class ObservedModal : DispatchProxy
{
    public IModalService Target { get; set; } = null!;
    public List<Type> Shown { get; } = [];
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "Show" && method.IsGenericMethod) Shown.Add(method.GetGenericArguments().Single());
        return method.Invoke(Target, args);
    }
}

#pragma warning disable BL0006
internal sealed class LoginRenderer(IServiceProvider services, ILoggerFactory logger) : Renderer(services, logger)
{
    private int root;
    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
    protected override void HandleException(Exception exception) => throw new InvalidOperationException("Shell render failed", exception);
    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
    public Task StartAsync(IModalService modal, Type? contentType = null, ClaimsPrincipal? user = null)
    {
        root = AssignRootComponentId(new ElectricStageHost());
        return RenderRootComponentAsync(root, ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["ContentType"] = contentType ?? typeof(AuthLinks), ["User"] = user ?? new ClaimsPrincipal(new ClaimsIdentity()), ["Modal"] = modal
        }));
    }
    private IEnumerable<RenderTreeFrame> Frames(int id)
    {
        var frames = GetCurrentRenderTreeFrames(id);
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames.Array[i];
            yield return frame;
            if (frame.FrameType == RenderTreeFrameType.Component)
                foreach (var child in Frames(frame.ComponentId)) yield return child;
        }
    }
    public string[] ActiveHrefs()
    {
        var frames = Frames(root).ToArray();
        var hrefs = new List<string>();
        for (var i = 0; i < frames.Length; i++)
        {
            if (frames[i].FrameType != RenderTreeFrameType.Element || frames[i].ElementName != "a") continue;
            var attributes = frames.Skip(i + 1).TakeWhile(f => f.FrameType == RenderTreeFrameType.Attribute).ToArray();
            if (attributes.Any(f => f.AttributeName == "aria-current" && Equals(f.AttributeValue, "page")))
                hrefs.Add(attributes.Single(f => f.AttributeName == "href").AttributeValue.ToString()!);
        }
        return hrefs.ToArray();
    }
    public Task ActivateLoginAsync()
    {
        var frames = Frames(root).ToArray();
        var button = Array.FindIndex(frames, f => f.FrameType == RenderTreeFrameType.Element && f.ElementName == "button");
        Assert.IsTrue(button >= 0, "Login must support Enter and Space with a native button.");
        var handler = frames.Skip(button + 1).TakeWhile(f => f.FrameType == RenderTreeFrameType.Attribute)
            .Single(f => f.AttributeName == "onclick").AttributeEventHandlerId;
        return DispatchEventAsync(handler, null, new MouseEventArgs());
    }
}
#pragma warning restore BL0006

internal sealed class ShellNavigation : NavigationManager
{
    public ShellNavigation() => Initialize("http://localhost/", "http://localhost/");
    protected override void NavigateToCore(string uri, bool forceLoad)
    {
        Uri = ToAbsoluteUri(uri).AbsoluteUri;
        NotifyLocationChanged(false);
    }
}

internal sealed class DrawerRuntime : IJSRuntime
{
    public DrawerReference Controller { get; } = new();
    public DrawerReference Module { get; }
    public DrawerRuntime() => Module = new() { Controller = Controller };
    public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
    {
        Assert.AreEqual("import", identifier);
        Assert.AreEqual("./js/stageNavigation.mjs", args![0]);
        return ValueTask.FromResult((T)(object)Module);
    }
    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args) => InvokeAsync<T>(identifier, args);
}

internal sealed class DrawerReference : IJSObjectReference
{
    public DrawerReference? Controller { get; init; }
    public bool Mounted { get; private set; }
    public bool Open { get; set; }
    public bool Disposed { get; private set; }
    public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
    {
        if (identifier == "mount") { Mounted = true; return ValueTask.FromResult((T)(object)Controller!); }
        if (identifier == "close") Open = false;
        if (identifier == "dispose") { Open = false; Disposed = true; }
        return ValueTask.FromResult(default(T)!);
    }
    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args) => InvokeAsync<T>(identifier, args);
    public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
}
