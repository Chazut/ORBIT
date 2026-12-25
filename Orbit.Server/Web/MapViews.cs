namespace Orbit.Server.Web;

/// <summary>One map render: svg + rotation + overlay bounds straight from the tarkov.dev interactive
/// map configs (same data raid-review uses). Tile-only maps use the shared floor catalogue.</summary>
/// <param name="HideLayers">Group ids to hide when the file stacks several floors (see <see cref="MapRenders"/>).</param>
public sealed record MapView(string? Svg, float Rot, float X1, float Z1, float X2, float Z2, string[]? HideLayers = null);

/// <summary>Map render metadata + world/view transforms shared by the zone editor and the
/// convergence preview on the Zones page.</summary>
public static class MapViews
{
#if !SPT5
    private static readonly MapView Customs = new("https://assets.tarkov.dev/maps/svg/Customs-Ground_Level.svg", 180, 698, -307, -372, 237);
#endif
    public static readonly Dictionary<string, MapView> Views = new()
    {
#if SPT5
        ["bigmap"] = new("https://assets.tarkov.dev/maps/svg/Customs-Ground_Level.svg", 180, 698, -307, -372, 237),
#else
        ["bigmap"] = Customs,
        [Orbit.Settings.CustomsBackport.Key] = Customs,
#endif
        ["factory4_day"] = new("https://assets.tarkov.dev/maps/svg/Factory-Ground_Floor.svg", 90, 77, -64.5f, -65.5f, 67.4f),
        ["factory4_night"] = new("https://assets.tarkov.dev/maps/svg/Factory-Ground_Floor.svg", 90, 77, -64.5f, -65.5f, 67.4f),
        ["Sandbox"] = new("https://assets.tarkov.dev/maps/svg/GroundZero-Ground_Level.svg", 180, 249, -124, -99, 364),
        ["Sandbox_high"] = new("https://assets.tarkov.dev/maps/svg/GroundZero-Ground_Level.svg", 180, 249, -124, -99, 364),
#if SPT5
        // One file holds every mall floor; the upper two are hidden so the ground level stays visible.
        ["Interchange"] = new("https://assets.tarkov.dev/maps/svg/Interchange.svg", 180, 598, -442, -433, 426, ["First_Floor", "Second_Floor"]),
#else
        ["Interchange"] = new("https://assets.tarkov.dev/maps/svg/Interchange-Ground_Level.svg", 180, 530, -439, -364, 452),
        // Interchange 1.0 layout (LennoxP90's Interchange Rework and Manimal's expansion backport both rebuild
        // it): tarkov.dev's current Interchange.svg is that layout, with the
        // mall floors as sibling groups; the upper two are hidden so the ground level stays visible.
        ["Interchange@rework"] = new("https://assets.tarkov.dev/maps/svg/Interchange.svg", 180, 598, -442, -433, 426, ["First_Floor", "Second_Floor"]),
#endif
        ["laboratory"] = new(null, 270, -80, -477, -287, -193),
        ["Labyrinth"] = new(null, 270, -52, -37, 53, 76),
        ["Lighthouse"] = new("https://assets.tarkov.dev/maps/svg/Lighthouse.svg", 180, 515, -998, -545, 725),
#if !SPT5
        // Lighthouse 1.0 backport (Manimal): same footprint, same public render for now.
        ["Lighthouse@rework"] = new("https://assets.tarkov.dev/maps/svg/Lighthouse.svg", 180, 515, -998, -545, 725),
#endif
        ["RezervBase"] = new("https://assets.tarkov.dev/maps/svg/Reserve-Ground_Level.svg", 180, 289, -293, -303, 244),
        ["Shoreline"] = new("https://assets.tarkov.dev/maps/svg/Shoreline-Ground_Level.svg", 180, 504, -415, -1056, 618),
        ["TarkovStreets"] = new("https://assets.tarkov.dev/maps/svg/StreetsOfTarkov-Ground_Level.svg", 180, 323, -295, -280, 532),
        ["Woods"] = new("https://assets.tarkov.dev/maps/svg/Woods.svg", 180, 646, -914, -761, 442),
    };

    public static (float x, float z) Rot(float x, float z, float deg)
    {
        var a = deg * MathF.PI / 180f;
        var c = MathF.Cos(a);
        var s = MathF.Sin(a);
        return (x * c - z * s, x * s + z * c);
    }
}
