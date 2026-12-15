using System.Net;

namespace Server.Tests;

public sealed class BrowserBootstrapTests
{
    [Theory]
    [InlineData("/", "Germany Weather Overview")]
    [InlineData("/Error", "Error")]
    public async Task PageTitle_RendersInTheSameModeAsItsOutlet(string path, string title)
    {
        await using var app = new WeatherApplicationFactory();
        using var client = app.CreateClient();
        var html = await client.GetStringAsync(path);
        Assert.Contains($"<title>{title}</title>", html);
        Assert.DoesNotContain(app.Logs.Messages, message => message.Contains("Sections cannot connect across render mode boundaries"));
    }

    [Fact]
    public async Task ThemePicker_IsPrerenderedAndThemeLoadsBeforeStyles()
    {
        await using var app = new WeatherApplicationFactory();
        using var client = app.CreateClient();
        var html = await client.GetStringAsync("/");
        var script = html.IndexOf("js/theme.js", StringComparison.Ordinal);
        Assert.True(script >= 0 && script < html.IndexOf("rel=\"stylesheet\"", StringComparison.Ordinal));
        Assert.Contains("role=\"radiogroup\" aria-label=\"Color theme\"", html);
        foreach (var choice in new[] { "system", "light", "dark" })
            Assert.Contains($"type=\"radio\" name=\"theme\" value=\"{choice}\"", html);
        using var response = await client.GetAsync("/js/theme.js");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task StationChildScripts_AreServedBeforeInteractiveStartup()
    {
        await using var app = new WeatherApplicationFactory();
        using var client = app.CreateClient();
        var html = await client.GetStringAsync("/");
        var startup = html.IndexOf("_framework/blazor.web.js", StringComparison.Ordinal);
        var picker = html.IndexOf("_content/Syncfusion.Blazor.DropDowns/scripts/sf-dropdownlist.min.js", StringComparison.Ordinal);
        Assert.True(startup > picker && picker >= 0);
        foreach (var (path, initializer) in new[]
        {
            ("_content/Syncfusion.Blazor.Inputs/scripts/sf-textbox.min.js", "sfBlazor.TextBox"),
            ("_content/Syncfusion.Blazor.Spinner/scripts/sf-spinner.min.js", "sfBlazor.Spinner")
        })
        {
            var reference = html.IndexOf(path, StringComparison.Ordinal);
            Assert.True(reference >= 0 && reference < picker);
            using var script = await client.GetAsync("/" + path);
            Assert.Equal(HttpStatusCode.OK, script.StatusCode);
            Assert.Contains(initializer, await script.Content.ReadAsStringAsync());
        }
    }
}
