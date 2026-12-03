using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Presets;

static class MapPreviewChecks
{
    public static void Run(Action<bool, string> check)
    {
        var baseline = JsonNode.Parse("""
        {"Config":{"rush":{"maps":{"bigmap":[
          {"id":"door","name":"Selected door","kind":"Marked","x":181,"y":6,"z":182,"radius":6,"loot_x":179,"loot_y":6,"loot_z":183,"loot_radius":20},
          {"id":"camp","name":"Other camp","kind":"Custom","x":400,"y":8,"z":410,"radius":30}
        ]}}},"Maps":{"bigmap":{
          "BuiltinZones":{"ZoneDormitory":{"Radius":{"Min":30,"Max":60}},"UnknownZone":{"Radius":{"Min":10,"Max":20}}},
          "CustomZones":[
            {"Name":"Selected zone","Position":{"x":10,"y":20},"Radius":{"Min":15,"Max":30},"FloorId":"base"},
            {"Name":"Other zone","Position":{"x":100,"y":200},"Radius":{"Min":15,"Max":30}}
          ],"Convergence":{"Enabled":true,"Radius":{"Min":15,"Max":30}}
        }}}
        """)!;
        var draft = baseline.DeepClone();
        var zone = draft["Maps"]!["bigmap"]!["CustomZones"]![0]!;
        zone["Position"]!["x"] = 50; zone["Radius"]!["Max"] = 40; zone["FloorId"] = "2nd-floor";
        PresetSelectionReview Review(JsonNode current) => new("test", "Test", PresetParts.ConfigAndZones, false, "", null,
            current.Deserialize<PresetSnapshot>()!, baseline.Deserialize<PresetSnapshot>()!);
        PresetReviewEntry Entry(PresetSelectionReview review, string name) => new PresetReviewSummary(review.Fields()).Maps.Single(m => m.Id == "bigmap").Entries.Single(e => e.Name == name);
        var review = Review(draft);
        var saved = JsonSerializer.Serialize(review.Snapshot());
        var preview = PresetEntryMapPreview.Create("bigmap", Entry(review, "Selected zone"));
        check(preview.Default.Count == 1 && preview.Draft.Count == 1, "Preview isolates selected zone from other entries");
        check(preview.Default[0].X == 10 && preview.Default[0].Z == 20 && preview.Draft[0].X == 50 && preview.Draft[0].Z == 20, "Zone movement compares correct world X/Z");
        check(preview.Default[0].MaxRadius == 30 && preview.Draft[0].MaxRadius == 40 && preview.Draft[0].MinRadius == 15, "Both radius bounds preserved");
        check(preview.Default[0].FloorId == "base" && preview.Draft[0].FloorId == "2nd-floor" && !preview.SameFootprint, "Floor change belongs to selected geometry");
        var builtin = PresetEntryMapPreview.Create("bigmap", Entry(review, "Zone Dormitory"));
        check(builtin.HasGeometry && builtin.SameFootprint && builtin.Draft[0].X == 172.1f && builtin.Draft[0].Z == 166.2f, "Built-in uses existing editor reference position");
        check(!PresetEntryMapPreview.Create("bigmap", Entry(review, "Unknown Zone")).HasGeometry, "Unknown built-in never invents an origin");
        check(!PresetEntryMapPreview.Create("bigmap", Entry(review, "Convergence")).HasGeometry, "Player-relative convergence has no fixed position");
        var marked = PresetEntryMapPreview.Create("bigmap", Entry(review, "Selected door"));
        check(marked.Default.Count == 2 && marked.Draft.Count == 2 && marked.Draft[0].X == 181 && marked.Draft[0].Z == 182, "Selected marked point includes door and own loot area only");
        check(marked.Draft[1].X == 179 && marked.Draft[1].Z == 183 && marked.Draft[1].MaxRadius == 20, "Loot geometry uses loot X/Z, not height");
        check(!string.IsNullOrEmpty(marked.Draft[0].FloorId), "Rush floor inferred from world position");
        check(saved == JsonSerializer.Serialize(review.Snapshot()), "Preview does not mutate detached review");
        var points = draft["Config"]!["rush"]!["maps"]!["bigmap"]!.AsArray();
        var first = points[0]!.DeepClone(); points.RemoveAt(0); points.Add(first);
        var reordered = PresetEntryMapPreview.Create("bigmap", Entry(Review(draft), "Selected door"));
        check(reordered.SameFootprint && reordered.Default[0].X == 181, "Reordering preserves before/after identity");
        var removed = baseline.DeepClone(); removed["Maps"]!["bigmap"]!["CustomZones"] = new JsonArray();
        var removedReview = Review(removed);
        foreach (var name in new[] { "Selected zone", "Other zone" })
        {
            var old = PresetEntryMapPreview.Create("bigmap", Entry(removedReview, name));
            check(old.Default.Count == 1 && old.Draft.Count == 0 && old.Default[0].X == (name == "Selected zone" ? 10 : 100), "Each removed entry retains its own geometry");
        }
        var added = baseline.DeepClone();
        added["Maps"]!["bigmap"]!["CustomZones"]!.AsArray().Add(JsonNode.Parse("""{"Name":"Added zone","Position":{"x":0,"y":0},"Radius":{"Min":0,"Max":10}}"""));
        var addition = PresetEntryMapPreview.Create("bigmap", Entry(Review(added), "Added zone"));
        check(addition.Default.Count == 0 && addition.Draft.Count == 1 && addition.Draft[0].X == 0, "Added zone has only draft geometry and zero coordinates are valid");
        review.Set(Entry(review, "Selected zone").Fields.Single(f => f.Path[^1] == "Max" && f.Path.Contains("Radius")), JsonValue.Create(-1));
        var invalid = PresetEntryMapPreview.Create("bigmap", Entry(review, "Selected zone"));
        check(invalid.Default.Count == 1 && invalid.Draft.Count == 0, "Invalid draft radius is omitted without losing valid default");
    }
}
