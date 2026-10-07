using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Server.Components.Pages;
using Syncfusion.Blazor;
using Page = Server.Components.Pages.Index;

namespace Server.Tests;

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
        Assert.DoesNotContain("Finding location", page.Find(".filter-help button").TextContent);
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
        page.Find("#latitude").Input("52.00");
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
}
