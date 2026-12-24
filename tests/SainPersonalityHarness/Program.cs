using System.Collections;
using System.Reflection;
using Comfort.Common;
using EFT;
using Orbit.Sain;
using SAIN.Components;
using SAIN.Models.Preset.Personalities;

int checks = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    checks++;
}

void Expect(BotOwner bot, string name, string scenario)
    => Check(SainPersonality.GetBrainName(bot) == name, scenario);

var bot = new BotOwner { Profile = new Profile { Id = "wanted" } };
Expect(null, null, "Null bot");
Expect(bot, null, "No world");
var world = new GameWorld();
Singleton<GameWorld>.Instance = world;
Expect(bot, null, "Manager not attached");
var manager = new BotManagerComponent();
world.Component = manager;
Expect(bot, null, "Bot dictionary not ready");
var bots = new Dictionary<string, object>();
manager.Bots = bots;
Expect(new BotOwner(), null, "Missing profile");
Expect(new BotOwner { Profile = new Profile() }, null, "Missing profile ID");
Expect(bot, null, "Empty dictionary");

// The dictionary key is deliberately different from the profile ID.
var player = new FakePlayer { ProfileId = "wanted" };
var info = new FakeInfo { Personality = EPersonality.Rat };
var component = new FakeComponent { Player = player, Info = info };
bots["null-entry"] = null;
bots["missing-properties"] = new object();
bots["wrong-player"] = new FakeComponent
{
    Player = new FakePlayer { ProfileId = "other" },
    Info = new FakeInfo { Personality = EPersonality.GigaChad }
};
bots["different-dictionary-key"] = component;
Expect(bot, "Rat", "Late attachment is visible on the very next call");

info.Personality = EPersonality.Chad;
Expect(bot, "Chad", "Personality values are not cached");
info.Personality = null;
Expect(bot, null, "Null personality");
info.Personality = EPersonality.GigaChad;
Expect(bot, "GigaChad", "Personality appearing after null is immediately visible");
info.ThrowOnRead = true;
Expect(bot, null, "Getter failure remains recoverable");
info.ThrowOnRead = false;
Expect(bot, "GigaChad", "Getter can recover without clearing metadata");
info.Personality = (EPersonality)999;
Expect(bot, "999", "Unknown enum value preserves old fallback");
component.Info = null;
Expect(bot, null, "Missing info");
component.Info = new object();
Expect(bot, null, "Info type without Personality");
component.Info = info;
info.Personality = EPersonality.Rat;
component.Player = null;
Expect(bot, null, "Missing player");
component.Player = new object();
Expect(bot, null, "Player type without ProfileId");
component.Player = player;

var alternatePlayer = new AlternatePlayer { ProfileId = "wanted" };
var alternateInfo = new AlternateInfo { Personality = EPersonality.Chad };
var alternate = new AlternateComponent { Player = alternatePlayer, Info = alternateInfo };
for (int i = 0; i < 20; i++)
{
    bots["different-dictionary-key"] = (i % 2 == 0) ? component : alternate;
    Expect(bot, i % 2 == 0 ? "Rat" : "Chad", "Mixed runtime types retain their own accessors");
}

var replacement = new Dictionary<string, object> { ["replacement-key"] = component };
manager.Bots = replacement;
Expect(bot, "Rat", "Dictionary object is not cached");
manager.Bots = new AlternateCollection { Values = new object[] { alternate } };
Expect(bot, "Chad", "Alternative collection shape");
manager.Bots = new object();
Expect(bot, null, "Collection without Values");
manager.Bots = new AlternateCollection();
Expect(bot, null, "Null Values");
manager.Bots = replacement;
player.ProfileId = "gone";
Expect(bot, null, "Profile ID is read live");
player.ProfileId = "wanted";
Expect(bot, "Rat", "Profile ID recovery");
replacement.Clear();
Expect(bot, null, "Removed bot is not retained by metadata cache");

// A new raid reuses types and IDs but must read the new manager and component.
var newManager = new BotManagerComponent
{
    Bots = new Dictionary<string, object> { ["new-raid"] = alternate }
};
Singleton<GameWorld>.Instance = new GameWorld { Component = newManager };
Expect(bot, "Chad", "Manager resets between raids");
Singleton<GameWorld>.Instance = null;
Expect(bot, null, "No lookup after raid exit");
Singleton<GameWorld>.Instance = new GameWorld { ThrowOnGet = true };
BotManagerComponent.Instance = manager;
replacement["reattached"] = component;
Expect(bot, "Rat", "Static manager fallback still works");
BotManagerComponent.Instance = null;

Check(SainPersonality.MapBrainToArchetype("Rat") == PersonalityArchetype.Cautious, "Rat mapping");
Check(SainPersonality.MapBrainToArchetype("Chad") == PersonalityArchetype.Aggressive, "Chad mapping");
Check(SainPersonality.MapBrainToArchetype("GigaChad") == PersonalityArchetype.VeryAggressive, "GigaChad mapping");
Check(SainPersonality.MapBrainToArchetype("unknown") == PersonalityArchetype.Average, "Unknown mapping");
Check(SainPersonality.MapBrainToArchetype(null) == PersonalityArchetype.Average, "Null mapping");

if (!args.Contains("--baseline"))
{
    // Verify bounded metadata caching as well as identical lookup results.
    var accessors = typeof(SainPersonality).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
        .Where(f => f.Name.EndsWith("Accessor")).Select(f => f.GetValue(null)).ToArray();
    Check(accessors.Length == 5, "All five repeated reflection lookups are cached");
    IDictionary Entries(object accessor) => (IDictionary)accessor.GetType()
        .GetField("_properties", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(accessor);
    var sizes = accessors.Select(a => Entries(a).Count).ToArray();
    for (int i = 0; i < 200; i++)
    {
        replacement["reattached"] = (i % 2 == 0) ? component : alternate;
        Expect(bot, i % 2 == 0 ? "Rat" : "Chad", "Warm mixed-type lookup");
    }
    Check(accessors.Select(a => Entries(a).Count).SequenceEqual(sizes),
        "Repeated lookups reuse metadata even when runtime types alternate");
    foreach (var accessor in accessors)
    {
        foreach (DictionaryEntry entry in Entries(accessor))
            Check(entry.Key is Type && (entry.Value == null || entry.Value is PropertyInfo),
                "Cache contains metadata only, no bot or raid objects");
    }
}

Console.WriteLine($"PASS: {checks} checks ({(args.Contains("--baseline") ? "baseline" : "cached")}): late attachment, live values, mixed types, errors, manager fallback, raid lifecycle, personality mappings.");

public class FakePlayer { public string ProfileId { get; set; } }
public sealed class AlternatePlayer : FakePlayer { }
public sealed class FakeComponent
{
    public object Player { get; set; }
    public object Info { get; set; }
}
public sealed class AlternateComponent
{
    public AlternatePlayer Player { get; set; }
    public AlternateInfo Info { get; set; }
}
public sealed class FakeInfo
{
    private object _personality;
    public bool ThrowOnRead { get; set; }
    public object Personality
    {
        get => ThrowOnRead ? throw new InvalidOperationException("Not ready") : _personality;
        set => _personality = value;
    }
}
public sealed class AlternateInfo { public EPersonality Personality { get; set; } }
public sealed class AlternateCollection { public object[] Values { get; set; } }
