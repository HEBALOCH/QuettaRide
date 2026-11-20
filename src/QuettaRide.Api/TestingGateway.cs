using Yarp.ReverseProxy.Configuration;

namespace QuettaRide;

internal static class TestingGateway
{
    public static void Configure(IServiceCollection services)
    {
        var paths = new[] { "/testing/api/{**rest}", "/testing/live/{**rest}" };
        var routes = paths.Select((path, i) => new RouteConfig
        {
            RouteId = "testing-" + i, ClusterId = "testing",
            Match = new RouteMatch { Path = path },
            Transforms = new IReadOnlyDictionary<string, string>[]
            {
                new Dictionary<string, string> { ["PathRemovePrefix"] = "/testing" },
                new Dictionary<string, string> { ["RequestHeaderRemove"] = "Cookie" },
                new Dictionary<string, string> { ["ResponseHeaderRemove"] = "Set-Cookie" }
            }
        }).ToArray();
        var cluster = new ClusterConfig
        {
            ClusterId = "testing",
            Destinations = new Dictionary<string, DestinationConfig> { ["api"] = new() { Address = "http://testing:8080/" } }
        };
        services.AddReverseProxy().LoadFromMemory(routes, new[] { cluster });
    }
}
