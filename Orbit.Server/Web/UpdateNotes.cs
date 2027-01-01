#if SPT5
namespace Orbit.Server.Web;

/// <summary>Offline release notes for the Updates page, newest first.</summary>
public static class UpdateNotes
{
    public sealed record Section(string Heading, string[] Items);

    public sealed record Note(string Version, string Date, string Title, Section[] Sections)
    {
        /// <summary>A release for SPT 4.1 or 4.0.</summary>
        public bool Legacy => Title.Contains("legacy", StringComparison.OrdinalIgnoreCase);
    }

    public static readonly Note[] All =
    [
        new("4.0.0-rc3", "SPT 4.1 and 5.0", "Ghost gunfire, squad movement and extraction fixes",
        [
            new("Ghost Mode and squads", [
                "With Real fights and Wake the Ghost group enabled, opposing squads can spot each other at range and wake up before they meet face to face.",
                "Snipers check the view from their overwatch position and confirm the target after waking. Their escorts can catch up if another squad was using the pathfinder.",
                "On SPT 5, simulated fights play gunfire again using the weapons the bots are carrying. Suppressors and distance still matter.",
            ]),
            new("Looting, patrols and extraction", [
                "Bots check for closed doors before taking loot, including in two-story Dorms.",
                "When raid time is running out, PMCs heading for extraction no longer stop to search a body. Squadmates keep their exit orders if the bot operating the extract leaves first.",
                "Bots can follow longer patrol routes in stages. Scavs can move on from areas with no reachable patrol points.",
                "Fixed quests showing up on the wrong map when several quests share an item.",
            ]),
            new("Map fixes", [
                "On Customs, bots can get through the opened padlock doors at Pump Station and Old Gas. They can reopen the Tarcone office doors on the way out.",
                "At ZB-013, bots have to reach the basement extraction zone. Standing on the floor above no longer counts.",
                "On Interchange, the PMC operating the Object 14 switch can walk into the open 11SR saferoom, use the lever and come back out.",
                "On Factory, bots no longer try to use the unreachable Courtyard Gate.",
            ]),
        ]),
        new("4.0.0-rc2", "SPT 4.1 and 5.0", "Ghost Mode controls, squad extractions and first aid",
        [
            new("Ghost Mode and patrols", [
                "Choose which bot types can enter Ghost Mode. Existing presets keep their settings.",
                "Magazine checks no longer interrupt the transition into Ghost Mode.",
                "Scavs can patrol locally if nearby cells have no reachable objective. Each bot checks its own route to distant patrol points.",
            ]),
            new("Squads and looting", [
                "Squads keep extracting when a member gets out. Airdrop guards check what they can see from their current stance.",
                "Bots check routes between floors and give up on loot they cannot reach sooner.",
                "Bots treat bleeds on blacked-out limbs before surgery and keep their magazines accessible when changing rigs.",
                "Bots resume interrupted searches after treatment or a busy inventory operation and check carry limits before changing rigs.",
            ]),
            new("SPT 5.0", [
                "On Interchange, bots can reach the inside of the 11SR saferoom and the Power Station car.",
                "On Customs, bots can get past swinging doors in Dorms and the Old Gas rail gate.",
                "Bots can refill empty spare magazines on patrol and find containers that appear late.",
                "ORBIT now handles late quest triggers and Birdeye's patrol without patching shared game methods.",
                "Sniper posts support both SAIN decision signatures. Pest Control accepts regular Scav patrols under the SPT 5 quest rules.",
                "The server uses the Forge ID com.chazut.orbit again. Update both DLLs together and keep your presets.",
            ]),
        ]),
        new("4.0.0-rc1", "SPT 5.0", "New factions, padlocks and Labs extractions",
        [
            new("SPT 5.0", [
                "Fums ported ORBIT 3.6.0 to SPT 5 and tested the first release candidate, originally distributed as ORBIT for SPT 5 v1.0.0.",
                "You need the official BigBrain 2.0.0 and Pathing Fixes. SAIN is optional: without it bots fight with the game's own AI, and every PMC squad uses the Average personality.",
                "Your 4.1 settings, presets and zones carry over. If you used one of the Customs, Interchange or Lighthouse map mods on 4.1, the zones you had for it become your zones for that map, because those layouts are now the normal maps.",
                "ORBIT stays off on Icebreaker, Terminal and the tutorial.",
            ]),
            new("New", [
                "Black Division and RUAF are supported like every other faction: roaming, looting, sprinting, Ghost Mode, or leave them on their vanilla behaviour.",
                "Bots can shoot off the new padlocks and loot padlocked crates. They have to be on the padlock side to do it, same as you.",
                "PMC squads on Labs can switch the power on and leave through the elevators, the gates or the water collector. Before, they couldn't use any exit that needs power.",
                "Sometimes a squad on Labs goes down and turns the lights off. It's a 20% chance per raid and you can change it or switch it off on the Multi-step page. Bring night vision.",
                "Freecam counts as a player for Ghost Mode, so bots near the camera wake up. It only works on the PC hosting the raid.",
            ]),
            new("Fixed", [
                "Bots now count the contents of ammo boxes and the attachments on guns when they work out what loot is worth. Full ammo boxes used to count as junk.",
                "Armour and helmets are compared by the plates in them, so bots stop swapping good armour for worse.",
                "A bot that woke up halfway through looting would have items jump straight into its bag. It now starts the animation again.",
                "Bots reload between fights when the magazine is getting low, and no longer switch back to an empty main gun they have no ammo for.",
                "Squads give up on an airdrop, rush or objective they can't get to and pick something else, instead of trying the same route all raid.",
                "The rescue for stuck bots no longer puts them through a wall or back where they were stuck.",
                "Scav squads no longer stand still for the rest of the raid once they run out of things to do nearby.",
                "Bots walk up to a door or switch before using it, instead of using it from a few metres away.",
            ]),
            new("Known issues", [
                "Fika is supported, but nobody has tested a co-op raid with two or more players yet.",
                "Zones you placed yourself on the old Customs, Interchange or Lighthouse stay exactly where you put them, so have a look at them in the zone editor.",
                "Bots still can't reach a few exits, like Coastal South Road on Lighthouse. They pick another one.",
            ]),
        ]),
        new("3.6.0", "16 Dec 2026", "SPT 4.1 legacy - Ghost Mode limits, squad looting and first aid on the move",
        [
            new("Choose how many bots stay awake", [
                "Set Maximum awake bots under Ghost Mode > Limiter. Leave it at 0 for no limit. Changes take effect next raid.",
                "Nearby squads get priority and stay together. Visible bots, close encounters and ongoing fights can temporarily take you over the limit.",
            ]),
            new("Looting as a squad", [
                "While one bot searches a body, a teammate can loot nearby on the same floor. Squadmates check the leftovers against their own preferences and free space.",
                "Bots walk up to loot behind doors they unlock and give up sooner on failed pickups. They are less likely to stop on the wrong floor or turn back on stairs.",
            ]),
            new("First aid on the move", [
                "Bots can walk while using first aid on patrol. They find cover and stop for surgery.",
                "Bots check what each treatment restored, avoid wasting kits and look for threats after waking up before starting surgery.",
                "ORBIT checks when it can resume patrol and treatment after combat with SAIN 4.6.0. SAIN 4.5.1 remains supported.",
            ]),
            new("Routes and extractions", [
                "Factory PMCs can choose Cellars or Med Tent Gate behind a locked door. Each squad or solo PMC gets one roll with a maximum chance of 20%.",
                "Bots ambushing an extract look for a view of the exit and hold their position. On Woods, they can route around the lake.",
                "Custom rushes prepare the next leg while the squad moves. A parked BTR no longer holds up nearby bots. Bots stop retrying quest steps completed by a squadmate.",
            ]),
            new("Performance and logging", [
                "ORBIT spreads route and floor checks across updates to reduce spikes in busy areas. Sprint diagnostics respect Quiet mode.",
            ]),
        ]),
        new("3.5.0", "2 Dec 2026", "SPT 4.1 legacy: full loot sweeps and smarter squad routes",
        [
            new("Looting", [
                "A loot objective has a 20% chance to become a full sweep: the squad checks every item and container it can reach in the area.",
                "After unlocking a door, bots go in and search what it opened up, Voron's hideout and the Shoreline cottage safe included.",
                "Each looter takes the nearest body. Bots keep mags, ammo, grenades, meds, keys and dogtags when making room.",
                "A bot that takes a gun off a body looks for mags or rounds for it.",
            ]),
            new("Quests and medicine", [
                "Squads pick quests that suit their level. A quest a player in the raid still needs gets picked more often.",
                "Bots top up on meds when they run low and heal on patrol.",
            ]),
            new("Movement", [
                "Woods lake extracts, the Old Gas pedestrian gate, squad spacing, doors and ledges all handled better. Door and ledge fixes by darkarchon.",
                "With COMET, ORBIT takes back over as soon as a fight ends.",
            ]),
            new("Performance", [
                "Quest checks spread over several frames, and less memory churn in inventory checks.",
            ]),
        ]),
        new("3.4.0", "28 Nov 2026", "SPT 4.1 legacy: smarter scavenging and smoother extractions",
        [
            new("New", [
                "A bot with a full bag can drop cheaper stuff to fit something better.",
                "Scav patrols can drift towards kill quests like Rite of Passage, Long Road and Safe Corridor.",
                "PMCs go prone next to a body to loot it, other bots crouch.",
                "Option to let bots take what's in your Pack 'n' Strap belt (off by default).",
            ]),
            new("Fixes", [
                "Bots find a way round to loot behind walls, tents and freight containers.",
                "Tarcone offices and Voron's hideout searched properly after unlocking.",
                "Reserve D-2 and Hermetic extracts resume after a fight. Fika packet error after extracting fixed.",
            ]),
        ]),
        new("3.3.0", "23 Nov 2026", "SPT 4.1 legacy",
        [
            new("New", [
                "Rush, sniper and other points placed off the walkable ground get moved to a reachable spot nearby.",
            ]),
            new("Fixes", [
                "Bots can loot an airdrop even when the crate's shell is in the way.",
                "PMCs going for ZB-014 on Woods unlock and open the gate.",
                "Bots stuck behind the same grenade danger take a detour. Bots leave your Pack 'n' Strap belt alone.",
            ]),
        ]),
        new("3.2.1", "19 Nov 2026", "SPT 4.1 legacy",
        [
            new("Fixes", [
                "Fixed an extract countdown error that stopped Fika sync loading on Fika 2.4.6 headless.",
            ]),
        ]),
        new("3.2.0", "19 Nov 2026", "SPT 4.1 legacy",
        [
            new("Changes", [
                "Squads spread out and check their flanks and rear while moving.",
                "Fika support is built in now: remove the old Orbit.Fika.dll.",
                "Fixes for door rushes at Dorms 314 and ULTRA Medical, corpse looting, and Fika car extracts.",
            ]),
        ]),
        new("3.1.1", "11 Nov 2026", "SPT 4.1 legacy",
        [
            new("Changes", [
                "Bots loot airdrops they reach instead of refusing, and keep a chosen airdrop through fights.",
                "Better camp, ambush and sniper spots, and squad members hold separate positions.",
                "Door and stuck-recovery fixes, and Ghost Mode fixes around inventory and waking.",
                "New public API so other mods can take a bot off ORBIT or keep it awake.",
            ]),
        ]),
        new("3.1.0", "31 Oct 2026", "SPT 4.1 legacy",
        [
            new("Changes", [
                "Review a preset before applying it, with a per-map preview of each changed zone and point.",
                "Camp points look for reachable cover inside their area.",
                "Bots no longer pick flare exits like Klimov Street. Loot extract thresholds raised.",
                "Debug exports from the host or headless only when asked for.",
            ]),
        ]),
        new("3.0.0", "26 Oct 2026", "SPT 4.1 legacy, with Fika addon 1.2.0",
        [
            new("New", [
                "Rush objectives: hunt spawns, search boss spots, loot marked rooms or custom targets.",
                "Sniper posts, ambushes and extract camping.",
                "Multi-step objectives: power, switches, keycards and doors for KIBA, ULTRA Medical, Saferoom, D-2, Hermetic and ZB-013.",
                "Airdrop detours, personality-based travel, squad regrouping, no-backpack extracts.",
            ]),
            new("Ghost Mode and performance", [
                "Ghost detection uses weather, light and night vision. Ghost snipers can spot awake enemies.",
                "More of the planning, pathing and looting spread over several frames.",
            ]),
            new("Fixes", [
                "Lots of fixes for doors, airdrops, ambushes, waking placement and floating guns.",
            ]),
        ]),
        new("2.1.1", "3 Oct 2026", "SPT 4.1 legacy",
        [
            new("Performance", [
                "Fixed a big stutter on first Ghost activity. Bot wake-ups spread out (50 ms apart by default).",
                "Performance logging that works with Quiet logging on.",
            ]),
            new("Looting", [
                "Squadmates follow the corpse looter and cover nearby, and resume their objective after.",
            ]),
        ]),
        new("2.1.0", "1 Oct 2026", "SPT 4.1 legacy",
        [
            new("Changes", [
                "Ghost movement for vanilla bots.",
                "Ghosts meeting awake bots, simulated fights and fight sounds, and Ghost hearing.",
                "Personal presets, addon presets, undo and redo. Zone editor floors and filters.",
                "Lots of movement, extraction and rescue fixes.",
            ]),
        ]),
        new("2.0.0", "7 Sep 2026", "SPT 4.1 legacy",
        [
            new("New", [
                "Ghost Mode: far-off bots sleep and keep moving cheaply.",
                "Web config page and zone editor.",
                "Bots don't path through minefields or border zones. Area roaming sliders per faction (thanks Andrewgdewar).",
            ]),
        ]),
        new("1.3.0", "20 Aug 2026", "SPT 4.1 legacy",
        [
            new("Changes", [
                "SPT 4.1 support. Fika door fix, corpse fixes, smarter extracts, spawn rescue rework.",
            ]),
        ]),
        new("1.2.1", "1 Jul 2026", "SPT 4.0 legacy",
        [
            new("Fixes", [
                "Bots stop at shut and locked doors and open them, and doors they open stay open.",
                "Bots go back to loot their own kills. 'Extract allowed for = None' blocks every extract.",
            ]),
        ]),
        new("1.2.0", "30 Jun 2026", "SPT 4.0 legacy",
        [
            new("Changes", [
                "Solo, emergency and loot extracts, and squad rally.",
                "Stuck bots free themselves, including ones spawned on a cut-off bit of map.",
                "Door unlocks only on the bot's own floor and nearby. Bloodhounds support.",
            ]),
        ]),
        new("1.1.0", "15 Jun 2026", "SPT 4.0 legacy",
        [
            new("Changes", [
                "Bots upgrade their guns, armour, rigs, bags, headsets and ammo from what they find.",
                "Doors work properly, better multi-floor looting and patrols, player convergence back.",
            ]),
        ]),
        new("1.0.0", "4 Jun 2026", "SPT 4.0 legacy, first release",
        [
            new("What's in it", [
                "Long-term squad objectives (kills, loot value, quests) and five SAIN personality types.",
                "ORBIT's own looting with per-personality value limits and realistic timings.",
                "Smart extracts, and Raid Review support.",
            ]),
        ]),
    ];
}
#endif
