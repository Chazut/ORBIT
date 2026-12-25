using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using Orbit.Helpers;

namespace Orbit.Sain;

/// <summary>
/// Reflective lookup against the SAIN plugin to read a bot's currently- assigned personality brain name (e.g.
/// "Rat", "GigaChad", "Wreckless"). SAIN is a hard dependency, but the brain attachment is asynchronous — the
/// BotComponent lives in <c>SAIN.Components.BotManagerComponent.Bots</c> (a dictionary keyed by Profile.Id,
/// not a UnityEngine Component on the BotOwner GameObject), and SAIN populates it 1-2 seconds after spawn.
/// Brain name resolution therefore returns null during that window — callers must defer use of the result
/// (see the deferred-personality path in <see cref="Orbit.Core.SquadRegistry"/>).
/// </summary>
public static class SainPersonality
{
    private static bool _initAttempted;
    private static bool _typesResolved;
    private static Type _botManagerComponentType;
    private static Type _ePersonalityType;
    private static PropertyInfo _botsProperty;
    private static PropertyInfo _instanceProperty;
    private static object _cachedBotManager;
    private static GameWorld _cachedBotManagerWorld;

    private static readonly CachedProperty _valuesAccessor = new("Values");
    private static readonly CachedProperty _playerAccessor = new("Player");
    private static readonly CachedProperty _profileIdAccessor = new("ProfileId");
    private static readonly CachedProperty _infoAccessor = new("Info");
    private static readonly CachedProperty _personalityAccessor = new("Personality");

    // Cache metadata only, never bot instances or personality values. Accessors remain valid across
    // raids, and separate entries support mixed component/player types without repeating discovery.
    private sealed class CachedProperty(string name)
    {
        private readonly Dictionary<Type, PropertyInfo> _properties = new();

        public object Read(object instance)
        {
            if (instance == null) return null;
            var type = instance.GetType();
            if (!_properties.TryGetValue(type, out var property))
            {
                property = type.GetProperty(name);
                _properties.Add(type, property);
            }
            return property?.GetValue(instance);
        }
    }

    public static bool IsSainAvailable => _typesResolved;

    internal static void ClearRaid()
    {
        _cachedBotManager = null;
        _cachedBotManagerWorld = null;
    }

    public static void InitIfNeeded()
    {
        if (_initAttempted) return;
        _initAttempted = true;

        try
        {
            _botManagerComponentType = Type.GetType("SAIN.Components.BotManagerComponent, SAIN");
            // SAIN 4.5 moved the enum to the SAIN.Preset.Shared assembly; older versions keep it in SAIN.
            _ePersonalityType = Type.GetType("SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality, SAIN.Preset.Shared")
                                ?? Type.GetType("SAIN.Models.Preset.Personalities.EPersonality, SAIN");
            if (_botManagerComponentType == null)
            {
                Log.Info("SainPersonality: SAIN.Components.BotManagerComponent not found — SAIN missing or version-mismatched. Every PMC will resolve to Average.");
                return;
            }
            if (_ePersonalityType == null)
            {
                Log.Info("SainPersonality: SAIN.Models.Preset.Personalities.EPersonality not found — SAIN missing or version-mismatched. Every PMC will resolve to Average.");
                return;
            }
            _botsProperty = _botManagerComponentType.GetProperty("Bots", BindingFlags.Public | BindingFlags.Instance);
            _instanceProperty = _botManagerComponentType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            _typesResolved = _botsProperty != null;
            Log.Info($"SainPersonality: reflection ready={_typesResolved} (BotManagerComponent={_botManagerComponentType.FullName}, EPersonality={_ePersonalityType.FullName}, BotsProp={_botsProperty != null}, InstanceProp={_instanceProperty != null})");
        }
        catch (Exception ex)
        {
            Log.Warning($"SainPersonality.InitIfNeeded threw: {ex.Message} — every PMC will resolve to Average");
            _typesResolved = false;
        }
    }

    private static object ResolveBotManager()
    {
        GameWorld gameWorld = null;
        try { gameWorld = Singleton<GameWorld>.Instance; }
        catch (Exception ex) { Log.Debug($"SainPersonality.ResolveBotManager: GameWorld.Instance threw: {ex.Message}"); }

        // SainPersonality is a STATIC class, so _cachedBotManager outlives the raid. It holds a plain
        // `object`, so a `!= null` check never trips Unity's destroyed-object "fake null" — at the 2nd
        // raid of a session we'd hand back the PREVIOUS raid's BotManagerComponent, whose Bots dict is
        // keyed by last raid's profileIds → every current bot reads as (none) → Average → timeout. Tie
        // the cache to the GameWorld it came from and drop it the moment the raid changes. (raid-review
        // re-resolves from a fresh GameWorld every call, which is why it never hit this.)
#if SPT5
        if (!Orbit.Helpers.Same.Ref(gameWorld, _cachedBotManagerWorld))
#else
        if (!ReferenceEquals(gameWorld, _cachedBotManagerWorld))
#endif
        {
            _cachedBotManager = null;
            _cachedBotManagerWorld = gameWorld;
        }

        if (_cachedBotManager != null) return _cachedBotManager;
        if (gameWorld == null) return null;

        // Prefer GameWorld.GetComponent (the canonical way SAIN attaches the manager). Fall back to the
        // static Instance property if present.
        try
        {
            var component = gameWorld.GetComponent(_botManagerComponentType);
            if (component != null)
            {
                _cachedBotManager = component;
                return _cachedBotManager;
            }
        }
        catch (Exception ex)
        {
            Log.Debug($"SainPersonality.ResolveBotManager via GameWorld.GetComponent failed: {ex.Message}");
        }
        if (_instanceProperty != null)
        {
            try
            {
                _cachedBotManager = _instanceProperty.GetValue(null);
                return _cachedBotManager;
            }
            catch (Exception ex)
            {
                Log.Debug($"SainPersonality.ResolveBotManager via Instance property failed: {ex.Message}");
            }
        }
        return null;
    }

    /// <summary>
    /// Reads the SAIN-assigned brain name for the given bot. Returns null if SAIN isn't loaded, the
    /// BotComponent hasn't been attached yet (typical in the 1-2 seconds after spawn), or the per-bot Info /
    /// Personality field couldn't be read. Caller must be defensive against the null and retry later if
    /// appropriate.
    /// </summary>
    public static string GetBrainName(BotOwner bot)
    {
        if (bot == null) return null;
        InitIfNeeded();
        if (!_typesResolved) return null;

        try
        {
            var manager = ResolveBotManager();
            if (manager == null) return null;
            var bots = _botsProperty.GetValue(manager);
            if (bots == null) return null;

            var profileId = bot.Profile?.Id;
            if (string.IsNullOrEmpty(profileId)) return null;

            // Always iterate Bots.Values + match against each botComponent.Player.ProfileId — same approach
            // as raid-review (Client/integrations/SAIN.cs). The previous fast-path via ContainsKey(profileId)
            // could return false EVEN WHEN the bot was in the dict — likely because SAIN changed the dict
            // keying between versions, or because the entry was added by SAIN's tick AFTER the squad lock
            // attempt of the same frame. Either way, raid-review reading the same dict at the same frame
            // succeeds with the iterate-Values approach. Slower (O(n) per lookup) but correct.
            object botComponent = null;
            var values = _valuesAccessor.Read(bots) as IEnumerable;
            if (values == null) return null;
            foreach (var bc in values)
            {
                var p = _playerAccessor.Read(bc);
                var pid = _profileIdAccessor.Read(p) as string;
                if (pid == profileId) { botComponent = bc; break; }
            }
            if (botComponent == null) return null;

            var info = _infoAccessor.Read(botComponent);
            if (info == null) return null;
            var personality = _personalityAccessor.Read(info);
            if (personality == null) return null;
            if (Enum.IsDefined(_ePersonalityType, personality))
                return Enum.GetName(_ePersonalityType, personality);
            return personality.ToString();
        }
        catch (Exception ex)
        {
            Log.Debug($"SainPersonality.GetBrainName({bot}) failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Maps a SAIN brain name to one of the five archetypes using the user's F12 mapping strings
    /// (comma-separated lists per archetype). Null / unknown brain names map to <see
    /// cref="PersonalityArchetype.Average"/>.
    /// </summary>
    public static PersonalityArchetype MapBrainToArchetype(string brainName)
    {
        if (string.IsNullOrWhiteSpace(brainName)) return PersonalityArchetype.Average;
        if (ContainsToken(ServerConfig.Personalities.BrainsTimmy, brainName)) return PersonalityArchetype.Timmy;
        if (ContainsToken(ServerConfig.Personalities.BrainsCautious, brainName)) return PersonalityArchetype.Cautious;
        if (ContainsToken(ServerConfig.Personalities.BrainsAggressive, brainName)) return PersonalityArchetype.Aggressive;
        if (ContainsToken(ServerConfig.Personalities.BrainsVeryAggressive, brainName)) return PersonalityArchetype.VeryAggressive;
        // Explicit Average mapping (default "Normal") — keeps the fallback semantic but lets the user surface
        // specific brain names in the F12 list. Unknown brains still fall through to Average via the return
        // below.
        if (ContainsToken(ServerConfig.Personalities.BrainsAverage, brainName)) return PersonalityArchetype.Average;
        return PersonalityArchetype.Average;
    }

    private static bool ContainsToken(string commaSeparated, string token)
    {
        if (string.IsNullOrEmpty(commaSeparated) || string.IsNullOrEmpty(token)) return false;
        foreach (var part in commaSeparated.Split(','))
        {
            if (string.Equals(part.Trim(), token, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
