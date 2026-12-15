using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Server.Components.Pages;
using Syncfusion.Blazor;
using Syncfusion.Blazor.DropDowns;
using Page = Server.Components.Pages.Index;

namespace Server.Tests;

[Collection(nameof(SyncfusionComponentCollection))]
public sealed class IndexComponentTests
{
    private static BunitContext CreateContext(WeatherTestEnvironment env)
    {
        var context = new BunitContext();
        context.Services.AddSyncfusionBlazor();
        context.Services.AddSingleton(env.Dashboard);
        context.Services.AddSingleton(env.Weather);
        context.Services.AddSingleton<TimeProvider>(env.Clock);
        context.Services.AddSingleton<IOptions<BrightSkyOptions>>(Microsoft.Extensions.Options.Options.Create(env.Settings));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Renderer.SetRendererInfo(new RendererInfo("Server", true));
        return context;
    }

    [Fact]
    public async Task GeolocationCancellation_IsRecoverableAndManualInputsStayAvailable()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var location = context.JSInterop.Setup<Page.BrowserLocation>("weatherDashboardLocation.get");
        var page = context.Render<Page>();
        page.WaitForAssertion(() => Assert.DoesNotContain("disabled", page.Find("button[type=submit]").Attributes.Select(attribute => attribute.Name)));
        var click = page.Find(".filter-help button").ClickAsync(new MouseEventArgs());
        page.WaitForAssertion(() => Assert.Contains("Finding location", page.Find(".filter-help button").TextContent));
        var manualDisabled = page.Find("#latitude").HasAttribute("disabled");
        location.SetException(new TaskCanceledException("Simulated JS timeout"));
        await click;
        Assert.False(manualDisabled);
        Assert.Contains("Enter coordinates", page.Find("#coordinate-error").TextContent);
        Assert.Equal("coordinate-hint", page.Find("#latitude").GetAttribute("aria-describedby"));
        Assert.DoesNotContain("Finding location", page.Find(".filter-help button").TextContent);
    }

    [Fact]
    public async Task CoordinateValidation_IsAssociatedOnlyWithInvalidFields()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var page = context.Render<Page>();
        page.WaitForAssertion(() => Assert.False(page.Find("button[type=submit]").HasAttribute("disabled")));
        Assert.Contains("October ·", page.Markup);
        Assert.DoesNotContain("October 2026 ·", page.Markup);
        await page.Find("#latitude").InputAsync(new() { Value = "91" });
        await page.Find("form").SubmitAsync(EventArgs.Empty);
        Assert.Equal("true", page.Find("#latitude").GetAttribute("aria-invalid"));
        Assert.Equal("coordinate-hint coordinate-validation", page.Find("#latitude").GetAttribute("aria-describedby"));
        Assert.Equal("false", page.Find("#longitude").GetAttribute("aria-invalid"));
        Assert.Equal("coordinate-hint", page.Find("#longitude").GetAttribute("aria-describedby"));
        Assert.Contains("latitude from -90", page.Find("#coordinate-validation").TextContent);

        await page.Find("#longitude").InputAsync(new() { Value = "-181" });
        Assert.Equal(2, page.FindAll(".text-input[aria-invalid='true']").Count);
        await page.Find("#latitude").InputAsync(new() { Value = "51,04" });
        Assert.Equal("coordinate-hint", page.Find("#latitude").GetAttribute("aria-describedby"));
        Assert.Equal("coordinate-hint coordinate-validation", page.Find("#longitude").GetAttribute("aria-describedby"));
        await page.Find("#longitude").InputAsync(new() { Value = "-180" });
        Assert.Empty(page.FindAll("#coordinate-validation, .text-input[aria-invalid='true']"));
    }

    [Fact]
    public async Task ManualEdit_PreventsLateGeolocationFromOverwritingCoordinates()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var location = context.JSInterop.Setup<Page.BrowserLocation>("weatherDashboardLocation.get");
        var page = context.Render<Page>();
        page.WaitForAssertion(() => Assert.False(page.Find("button[type=submit]").HasAttribute("disabled")));
        var click = page.Find(".filter-help button").ClickAsync(new MouseEventArgs());
        page.WaitForAssertion(() => Assert.Contains("Finding location", page.Find(".filter-help button").TextContent));
        await page.Find("#latitude").InputAsync(new() { Value = "52.00" });
        location.SetResult(new(48, 11, null));
        await click;
        Assert.Equal("52.00", page.Find("#latitude").GetAttribute("value"));
        Assert.DoesNotContain("48.00", page.Markup);
    }

    [Fact]
    public async Task DisposingThePage_CancelsPendingLocationInterop()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var location = context.JSInterop.Setup<Page.BrowserLocation>("weatherDashboardLocation.get");
        var page = context.Render<Page>();
        page.WaitForAssertion(() => Assert.False(page.Find("button[type=submit]").HasAttribute("disabled")));
        var click = page.Find(".filter-help button").ClickAsync(new MouseEventArgs());
        page.WaitForAssertion(() => Assert.Contains("Finding location", page.Find(".filter-help button").TextContent));
        var token = Assert.Single(context.JSInterop.Invocations["weatherDashboardLocation.get"]).CancellationToken;
        Assert.True(token.HasValue && token.Value.CanBeCanceled);
        await page.Instance.DisposeAsync();
        Assert.True(token.Value.IsCancellationRequested);
        location.SetException(new TaskCanceledException());
        await click;
    }

    [Fact]
    public void CurrentConditions_RenderWhileHistoricalRequestsAreStillPending()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var historical = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        env.Handler.BeforeResponse = (uri, token) => uri.AbsolutePath == "/weather" ? historical.Task.WaitAsync(token) : Task.CompletedTask;
        var page = context.Render<Page>();
        try
        {
            page.WaitForAssertion(() => Assert.Contains("18.0", page.Find(".current-weather").TextContent));
            Assert.Contains("Loading historical comparison", page.Markup);
            Assert.Contains("Loading monthly summary", page.Markup);
            Assert.Contains("Loading monthly comparison", page.Markup);
            Assert.Equal("false", page.Find(".current-weather").ParentElement!.GetAttribute("aria-busy")?.ToLowerInvariant());
        }
        finally { historical.TrySetResult(); }
        page.WaitForAssertion(() => Assert.DoesNotContain("Loading monthly", page.Markup));
    }

    [Fact]
    public async Task StationSelection_OnlyRefreshesForAnActualUserChange()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var page = context.Render<Page>();
        page.WaitForAssertion(() => Assert.False(page.Find("button[type=submit]").HasAttribute("disabled")));
        var events = page.FindComponent<ComboBoxEvents<string, WeatherStationOption>>().Instance;
        var station = new WeatherStationOption { Id = "berlin", Text = "Berlin", Latitude = 52.52, Longitude = 13.4 };
        var requests = env.Handler.Requests.Count;
        ChangeEventArgs<string, WeatherStationOption> Selection(bool interacted)
        {
            var args = new ChangeEventArgs<string, WeatherStationOption>();
            // The vendor exposes getters in its reference assembly but populates these setters at runtime.
            args.GetType().GetProperty(nameof(args.ItemData))!.SetValue(args, station);
            args.GetType().GetProperty(nameof(args.IsInteracted))!.SetValue(args, interacted);
            return args;
        }
        await page.InvokeAsync(() => events.ValueChange.InvokeAsync(Selection(false)));
        Assert.Equal(requests, env.Handler.Requests.Count);
        await page.InvokeAsync(() => events.ValueChange.InvokeAsync(Selection(true)));
        Assert.Equal("52.52", page.Find("#latitude").GetAttribute("value"));
        Assert.Equal("13.40", page.Find("#longitude").GetAttribute("value"));
        Assert.Contains("Coordinates 52.52, 13.40", page.Find(".page-status").TextContent);
    }

    [Fact]
    public async Task NewLocation_CancelsAndSupersedesAnOlderPendingDashboard()
    {
        using var env = new WeatherTestEnvironment();
        using var context = CreateContext(env);
        var older = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        env.Handler.BeforeResponse = (uri, token) => uri.AbsolutePath == "/weather" && uri.Query.Contains("lat=51.04")
            ? older.Task.WaitAsync(token) : Task.CompletedTask;
        var page = context.Render<Page>();
        page.WaitForAssertion(() => Assert.Contains("18.0", page.Find(".current-weather").TextContent));
        await page.Find("#latitude").InputAsync(new() { Value = "52.52" });
        var refresh = page.Find("form").TriggerEventAsync("onsubmit", new EventArgs());
        older.TrySetResult();
        await refresh;
        page.WaitForAssertion(() => Assert.Contains("Coordinates 52.52, 13.74", page.Find(".page-status").TextContent));
        Assert.DoesNotContain("Loading monthly", page.Markup);
    }
}
