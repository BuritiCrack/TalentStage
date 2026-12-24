using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace LogisticoWebAPI.Frontend.Layout;

public partial class NavMenu : IAsyncDisposable
{
    [Inject] private IJSRuntime JavaScript { get; set; } = null!;
    [Inject] private NavigationManager Navigation { get; set; } = null!;
    private ElementReference navigationRoot;
    private IJSObjectReference? module;
    private IJSObjectReference? controller;
    private Task initialization = Task.CompletedTask;
    private bool disposed;

    protected override void OnInitialized() => Navigation.LocationChanged += LocationChanged;
    protected override Task OnAfterRenderAsync(bool firstRender)
        => firstRender ? initialization = InitializeAsync() : Task.CompletedTask;

    private async Task InitializeAsync()
    {
        module = await JavaScript.InvokeAsync<IJSObjectReference>("import", "./js/stageNavigation.mjs");
        if (!disposed) controller = await module.InvokeAsync<IJSObjectReference>("mount", navigationRoot);
    }

    private string? CurrentPage(string href)
    {
        var path = new Uri(Navigation.Uri).AbsolutePath.TrimEnd('/');
        var target = new Uri(Navigation.ToAbsoluteUri(href).AbsoluteUri).AbsolutePath.TrimEnd('/');
        return path.Equals(target, StringComparison.OrdinalIgnoreCase) ||
            (target.Length > 0 && path.StartsWith(target + "/", StringComparison.OrdinalIgnoreCase)) ? "page" : null;
    }

    private void LocationChanged(object? sender, LocationChangedEventArgs args) => _ = InvokeAsync(async () =>
    {
        if (disposed) return;
        if (controller is not null) await controller.InvokeVoidAsync("close");
        StateHasChanged();
    });

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        Navigation.LocationChanged -= LocationChanged;
        try
        {
            await initialization;
            if (controller is not null)
            {
                await controller.InvokeVoidAsync("dispose");
                await controller.DisposeAsync();
            }
            if (module is not null) await module.DisposeAsync();
        }
        catch (JSDisconnectedException) { /* The browser context is already gone. */ }
    }
}
