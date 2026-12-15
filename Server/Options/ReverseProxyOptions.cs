namespace Server.Options;

public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";
    public string[] KnownProxies { get; set; } = [];
    public string[] KnownNetworks { get; set; } = [];
    public int ForwardLimit { get; set; } = 1;
}
