using EFT.Interactive;
using Orbit.Navigation;
using UnityEngine;

#if SPT5
const bool overheadBlocked = false;
#else
const bool overheadBlocked = true;
#endif

var checks = 0;
void Check(string label, bool expected, Vector3 position, params BorderZone[] zones)
{
    Object.Zones = zones;
    DangerZones.Refresh();
    var actual = DangerZones.IsInside(position);
    if (actual != expected)
        throw new System.Exception($"{label} expected blocked={expected}, got {actual}");
    checks++;
    DangerZones.Clear();
}

static BoxCollider Box(float bottom, float height = 10f) => new()
{
    bounds = new Bounds(new Vector3(-800, bottom, 0), new Vector3(300, height, 300))
};
static SniperFiringZone Sniper(BoxCollider collider) => new() { Collider = collider };

// Woods ZoneDepo. Both horizontal trigger tests report a hit below the physical boxes.
var scav = new Vector3(-707.77f, 8.15f, 118.46f);
var high = Sniper(Box(13.31f));
Check("Woods overhead sniper", overheadBlocked, scav, high);
Check("Woods two overhead snipers", overheadBlocked, new(-708.8f, 8.09f, 121.67f), high, Sniper(Box(15.20f)));
Check("at four metre boundary", true, scav, Sniper(Box(scav.y + 4f)));
Check("just beyond boundary", overheadBlocked, scav, Sniper(Box(scav.y + 4.01f)));
Check("inside box", true, scav, Sniper(Box(7f)));
Check("above box", true, scav, Sniper(Box(-8f)));
Check("missing collider", true, scav, Sniper(null));
Check("invalid lower bound", true, scav, Sniper(Box(float.NaN)));
Check("empty bounds", true, scav, Sniper(Box(15f, 0f)));
Check("unreadable bounds", true, scav, Sniper(new BoxCollider { FailRead = true }));
var disabled = Box(15f);
disabled.enabled = false;
Check("disabled collider", true, scav, Sniper(disabled));
var inactive = Box(15f);
inactive.gameObject.activeInHierarchy = false;
Check("inactive collider", true, scav, Sniper(inactive));
Check("other border zone", true, scav, new BorderZone { Collider = Box(15f) });
Check("overlapping minefield", true, scav, high, new Minefield { Collider = Box(15f) });
Check("overlapping sniper at ground level", true, scav, high, Sniper(Box(7f)));
Check("outside trigger", false, scav, new SniperFiringZone { Triggered = false });
DirectionalMineSafety.Blocked = true;
Check("directional mine", true, scav, high);
System.Console.WriteLine($"DangerZones passed {checks} checks.");
