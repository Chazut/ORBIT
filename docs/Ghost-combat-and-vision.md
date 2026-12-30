# Ghost combat and vision

Ghost fights model distant encounters while bodies are asleep. They are separate from awake SAIN combat.

## Three modes

| Mode | Result |
|---|---|
| Simulated, default | Eligible hostile Ghost groups fight through a timed statistical simulation. |
| Real | Contact wakes both groups and lets their normal AI fight. This costs real off-screen combat CPU. |
| Off | Ghost groups ignore these simulated/real-contact encounters. Other wake rules still exist. |

With **Real fights** and **Wake the Ghost group**, an awake squad can spot a sleeping enemy beyond the normal proximity radius. The sleeping squad can also spot the awake one. Both use the same detection rules as simulated fights. For example, a PMC you keep awake can trigger a distant Scav wake through a scope. Only the sleeping group needs free slots under **Maximum awake bots**. Its normal AI takes over once it wakes, so a contact does not guarantee a shot.

**Frequency** changes contact odds and rematch cooldown. **Lethality** changes simulated casualty amounts, from 0.5x to 2x. Neither setting boosts only PMCs.

For longer off-screen survival, try Rare frequency and lower lethality. If the deaths happen while bots are awake, change the relevant SAIN or native combat setup instead; Ghost lethality does not tune those shots.

## Detection and vision

The system uses game hostility, equipment/optic-based reach and physical line of sight. Terrain, buildings and vegetation checks can block a contact. A scope increases potential reach; it does not grant vision through the map.

If the nearest two bots cannot see each other, ORBIT checks whether another pair has a clear view. Each encounter still gets one detection roll. After a miss, the groups can try again once they are 25% closer and at least two seconds have passed. At a steady distance they retry after 30 seconds. A clear contact within 20 m still bypasses the wait after a miss. Completed fights keep their full cooldown.

Weather and light matter. The visibility bridge reads current game fog, rain, cloud and time data and uses the observer's SAIN settings when applicable, with a native fallback otherwise. Indoor status is refreshed from the Ghost's current position. Night-capable equipment helps with darkness, but does not remove fog and weather limits.

This is not an exact ray-traced copy of what the player's graphics look like. A visual mod's custom fog that does not update the game weather data is not automatically modeled.

## What a simulated fight changes

- It plays over a time window rather than instantly deleting a group.
- Audible shots use participating weapons and suppressor-appropriate sounds.
- Casualties use the real death path and leave real lootable corpses.
- Survivors can lose limb health and slowly recover simulated damage after a delay.
- If a side wakes, remaining scripted casualties and attrition are cancelled. A real encounter is started only if current visibility/contact still supports it.

## Technical deep dive: strength and casualties

The implementation computes a strength contribution per living member from difficulty, inventory worth and current health. Inventory worth is an approximation of equipment strength, **not a detailed ballistic armour simulation**.

```text
member contribution = (difficulty factor + min(1.5, inventory worth / 400000))
                    * health factor
unit strength = sum(member contributions) * PMC archetype factor
fight roll = unit strength * range fitness * weapon fitness
           * night disadvantage * random factor from 0.7 to 1.3
```

Difficulty factors are 0.85 Easy, 1 Normal, 1.15 Hard and 1.3 Impossible. Health scales from a 0.35 floor toward 1 at full health. PMC archetype factors are 0.8 Timmy, 0.9 Cautious, 1 Average, 1.15 Aggressive and 1.3 Very aggressive. Native groups without that PMC profile use a neutral archetype factor.

Distance and weapon suitability affect the result. Buckshot has a 50 m effective-kill-range cap in the simulation. Long-range exchanges are less lethal. The losing side's casualty budget starts at one, increases for larger strength ratios and is multiplied by configured lethality and distance reduction. Fractional budgets use probabilistic rounding: 1.4 means one casualty 60% of the time and two 40%, before actual victim eligibility checks.

Before applying a scheduled kill, the system still needs a valid sleeping victim and an eligible opposing attacker with range/contact. A planned casualty can be dropped if those conditions no longer hold. Winners can also lose a member in a close result.

## Technical deep dive: wounds, audio and escalation

Simulated survivor attrition directly reduces a limb's health instead of running a normal bullet hit that could generate real bleeds on an inactive body. The damage-wake baseline is rebased so its own simulation does not immediately wake everyone. Subsequent real damage can still wake the bot.

Simulated self-care starts after a 30 s damage delay and heals at 1.2 HP/s. It does not repair a destroyed body part through virtual surgery. This should not be confused with normal awake medicine use or a promise that a medical item was consumed for each simulated health change.

Audio has a per-fight/per-shooter schedule. Remaining sound is stopped when the shooter dies, wakes or leaves the fight. Audio is evidence of a simulated encounter, not a literal ballistic trace for every heard shot. Fika support forwards the authoritative timing to listeners.

Weather samples refresh on a 2 s cadence, including while bots sleep. Personal observer data and indoor state are refreshed as necessary. On an invalid optional weather integration, the code logs the fallback rather than allowing invalid numeric values into reach comparisons.

## Source references

These are the files behind this page.

- [Orbit/Systems/DormancySystem.cs](../Orbit/Systems/DormancySystem.cs)
- [Orbit/Systems/GhostVisibility.cs](../Orbit/Systems/GhostVisibility.cs)
- [Orbit/Systems/GhostVisibilityModel.cs](../Orbit/Systems/GhostVisibilityModel.cs)

---

[Guide home](README.md) | [Settings](Settings-reference.md) | [Troubleshooting](Troubleshooting.md) | [Report a problem](Debug-reports-and-Raid-Review.md) | [About ORBIT](About-ORBIT.md)
