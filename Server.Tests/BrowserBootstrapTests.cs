using System.Net;

namespace Server.Tests;

public sealed class BrowserBootstrapTests
{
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
