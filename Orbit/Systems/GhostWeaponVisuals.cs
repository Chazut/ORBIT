using System;
using System.Collections.Generic;
using EFT;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

// Held firearms live outside the player's hierarchy. Hide their visuals without disabling
// the controller, animator, inventory operations or Ghost combat sound player.
internal static class GhostWeaponVisuals
{
    private sealed class Mask
    {
#if SPT5
        // SPT 5.0 performance (2026-12-14): each entry keeps the component's Transform from the scan, and the mask keeps the
        // root's. Belongs used to read component.gameObject, component.transform and Root.transform on every visit: three new
        // interop wrappers and two native calls per renderer, for every renderer of a sleeping bot's weapon.
        internal sealed class Entry<T>
        {
            internal Transform Transform;
            internal T Original;
        }

#endif
        internal Player Player;
        internal GameObject Root;
#if SPT5
        private Transform _rootTransform;
#endif
        internal float NextScan;
#if SPT5
        internal readonly Dictionary<Renderer, Entry<bool>> Renderers = new();
        internal readonly Dictionary<Light, Entry<bool>> Lights = new();
#else
        internal readonly Dictionary<Renderer, bool> Renderers = new();
        internal readonly Dictionary<Light, bool> Lights = new();
#endif
        internal readonly List<Renderer> RendererScratch = new();
        internal readonly List<Light> LightScratch = new();

        internal void Hide()
        {
            if (Time.time >= NextScan)
            {
                using var scan = TransitionPerformance.Measure(TransitionPhase.GhostVisualScan);
                NextScan = Time.time + 2f;
#if SPT5
                _rootTransform = Root.transform;
                Il2Cpp.ComponentsInChildren(_rootTransform, true, RendererScratch);
#else
                Root.GetComponentsInChildren(true, RendererScratch);
#endif
                foreach (var renderer in RendererScratch)
                    if (renderer != null && !Renderers.ContainsKey(renderer))
#if SPT5
                        Renderers.Add(renderer, new Entry<bool> { Transform = renderer.transform, Original = renderer.forceRenderingOff });
                Il2Cpp.ComponentsInChildren(_rootTransform, true, LightScratch);
#else
                        Renderers.Add(renderer, renderer.forceRenderingOff);
                Root.GetComponentsInChildren(true, LightScratch);
#endif
                foreach (var light in LightScratch)
#if SPT5
                    if (light != null && !Lights.ContainsKey(light))
                        Lights.Add(light, new Entry<bool> { Transform = light.transform, Original = light.enabled });
#else
                    if (light != null && !Lights.ContainsKey(light)) Lights.Add(light, light.enabled);
#endif
            }
            using var apply = TransitionPerformance.Measure(TransitionPhase.GhostVisualApply);
            foreach (var pair in Renderers)
#if SPT5
                if (Belongs(pair.Key, pair.Value.Transform)) pair.Key.forceRenderingOff = true;
#else
                if (Belongs(pair.Key)) pair.Key.forceRenderingOff = true;
#endif
            foreach (var pair in Lights)
#if SPT5
                if (Belongs(pair.Key, pair.Value.Transform)) pair.Key.enabled = false;
#else
                if (Belongs(pair.Key)) pair.Key.enabled = false;
#endif
        }

        internal void Restore(bool waking)
        {
            foreach (var pair in Renderers)
                // A culling mod may have released its mask while this bot slept. Replaying
                // that captured mask at wake can hide the weapon with no owner left to show it.
#if SPT5
                if (Belongs(pair.Key, pair.Value.Transform)) pair.Key.forceRenderingOff = waking ? false : pair.Value.Original;
#else
                if (Belongs(pair.Key)) pair.Key.forceRenderingOff = waking ? false : pair.Value;
#endif
            foreach (var pair in Lights)
#if SPT5
                if (Belongs(pair.Key, pair.Value.Transform)) pair.Key.enabled = pair.Value.Original;
        }

        // Transform.IsChildOf is also true for the root itself, so this covers components on the root object.
        private bool Belongs(Component component, Transform transform) => component != null && transform != null
            && _rootTransform != null && transform.IsChildOf(_rootTransform);
#else
                if (Belongs(pair.Key)) pair.Key.enabled = pair.Value;
        }

        private bool Belongs(Component component) => component != null && Root != null
            && (component.gameObject == Root || component.transform.IsChildOf(Root.transform));
#endif
    }

    private static readonly Dictionary<GameObject, Mask> ByRoot = new();
    private static readonly List<Mask> Active = new();
    private static int _cursor, _errors;

    internal static void Sleep(Player player)
    {
        try { Hide(player, player?.HandsController?.ControllerGameObject); }
        catch (Exception error) { Failure(error); }
    }

    internal static void Hide(Player player, GameObject root)
    {
        try
        {
            if (player == null || root == null || root.GetComponent<WeaponPrefab>() == null) return;
            if (ByRoot.TryGetValue(root, out var previous))
            {
                if (previous.Player == player) { previous.Hide(); return; }
                Release(root);
            }
            // Parent/ReturnToPool patches release the old lease before a prefab is reused.
            Release(root);
            var mask = new Mask { Player = player, Root = root };
            ByRoot.Add(root, mask); Active.Add(mask);
            mask.Hide();
            Report(mask, "hidden");
        }
        catch (Exception error) { Failure(error); }
    }

    internal static void Wake(Player player)
    {
#if SPT5
        if (Orbit.Helpers.Same.Ref(player, null)) return;
#else
        if (ReferenceEquals(player, null)) return;
#endif
        for (var i = Active.Count - 1; i >= 0; i--)
#if SPT5
            if (Orbit.Helpers.Same.Ref(Active[i].Player, player)) Release(Active[i].Root, waking: true);
#else
            if (ReferenceEquals(Active[i].Player, player)) Release(Active[i].Root, waking: true);
#endif
    }

    internal static void Release(GameObject root, bool waking = false)
    {
#if SPT5
        if (Orbit.Helpers.Same.Ref(root, null) || !ByRoot.TryGetValue(root, out var mask)) return;
#else
        if (ReferenceEquals(root, null) || !ByRoot.TryGetValue(root, out var mask)) return;
#endif
        ByRoot.Remove(root); Active.Remove(mask);
        try { mask.Restore(waking); Report(mask, waking ? "visible after wake" : "restored"); }
        catch (Exception error) { Failure(error); }
    }

    internal static void Tick()
    {
        // One tracked weapon per frame. Rescan each hierarchy at most every two seconds,
        // reusing component lists; new hands are hidden immediately by WeaponPrefab.Parent.
        if (Active.Count == 0) return;
        if (_cursor >= Active.Count) _cursor = 0;
        var mask = Active[_cursor++];
        try
        {
            if (mask.Player == null || mask.Root == null || !DormancySystem.IsDormantProfile(mask.Player.ProfileId)
                || mask.Player.HealthController is not { IsAlive: true })
            { Release(mask.Root); return; }
            // Parent can run before HandsController is assigned. Keep this lease until
            // wake, death or ReturnToPool rather than exposing the incoming weapon mid-swap.
            mask.Hide();
        }
        catch (Exception error) { Release(mask.Root); Failure(error); }
    }

    internal static void Clear()
    {
        while (Active.Count > 0) Release(Active[Active.Count - 1].Root);
        _cursor = _errors = 0;
    }

    private static void Report(Mask mask, string action)
    {
        if (!Log.DebugEnabled && !PerformanceJournal.Enabled) return;
        var detail = $"{action} renderers={mask.Renderers.Count} lights={mask.Lights.Count}";
        Log.Debug($"GHOST WEAPON: {mask.Player?.ProfileId} {detail}");
        PerformanceJournal.Event("ghost-weapon", mask.Player?.ProfileId, detail);
    }

    private static void Failure(Exception error)
    {
        if (++_errors <= 3) Log.Warning($"GHOST WEAPON: visual state failed: {error}");
    }
}
