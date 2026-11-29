using System;
using Orbit.Navigation;

internal static class RecordedRoutesTests
{
    internal static void Run(Action<bool, string> check)
    {
        const string sandboxSite = "6b12148fcfb44d009f79dbc5a17225c1";
        var before = GC.GetAllocatedBytesForCurrentThread();
        var missing = RecordedRouteLibrary.Sniper("Sandbox", sandboxSite);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(missing == null && allocated < 8192, "Sniperpoint02 resolves without allocating the route catalogue");

        const string reserveSite = "1455da6c776640439384c1d5aaee4f86";
        check(RecordedRouteLibrary.Sniper("REZERVBASE", reserveSite) == "dome"
            && RecordedRouteLibrary.Sniper("Sandbox", reserveSite) == null, "recorded sites respect their map");
        check(RecordedRouteLibrary.Has("ReZeRvBaSe", "d2-gate")
            && !RecordedRouteLibrary.Has("Sandbox", "d2-gate"), "typed route lookup remains map-specific");

        int d2 = 0;
        foreach (var route in RecordedRouteLibrary.Routes)
        {
            check(route.Points.Length > 0, "recorded variant has points");
            if (!RecordedRouteLibrary.Matches(route, "rezervbase", "d2-gate")) continue;
            if (d2 > 0) check(ReferenceEquals(route.Points, D2TransitHints.Paths[d2 - 1]), "D2 approach variants keep their order");
            d2++;
        }
        check(d2 == 3, "all three D2 gate approaches remain available");
        var post = RecordedRouteLibrary.Post("interchange-roof", 0);
        check(post.x == -205.591f && post.y == 30.526f && post.z == -346.176f, "authored roof post preserved");
    }
}
