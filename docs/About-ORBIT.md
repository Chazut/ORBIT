# About ORBIT

[Chazut](https://github.com/Chazut) created ORBIT and [Fums](https://github.com/MrFums) ported it to SPT 5. They now maintain both SPT versions together. Please [report bugs for either version](https://github.com/Chazut/ORBIT/issues) with your SPT and ORBIT versions.

The 5.0 port was made with AI as well.

**Everything from here to the credits is Chazut's own text about the original mod**, copied from their wiki. "I" means Chazut.

## AI usage

**I'm a C# developer with over 10 years of experience, and I use AI to generate ORBIT's code.**

**In my view, writing code is only a small part of creating a mod on this scale.** Much of the work is deciding how everything should behave and making it work together: extensive test raids, reproducing bugs, analysing logs and Raid Review recordings, building diagnostic dashboards, tuning performance and checking for regressions.

AI lets me spend less time writing the implementation and more time on that work. I still have to question its output, test it against what actually happens in-game, and keep iterating until the result feels right. The design choices and responsibility for what I release remain mine.

**I'm proud of ORBIT's stability, reliability and quality today.** They reflect that ongoing work and the feedback of people testing it. I hope you'll judge the mod by how it plays and how it is maintained.

## Origins & lessons learned

ORBIT started as a personal project: a fork of **Phobos**, with looting code from **Looting Bots**. It grew from there into the mod you see today.

**I made a mistake when I first shared it:** I published on the Forge without asking either author for permission first. I wrongly assumed the MIT licenses were all I needed, without checking the Forge's additional permission requirements. Looking back, I feel bad about how I handled it, and I understand why the authors were upset.

I took the mod down and contacted them. **Janky gave permission to continue using Phobos. Arch did not give permission to reuse Looting Bots' code**, so I removed that implementation and rebuilt the looting system from scratch before republishing.

Phobos remains part of ORBIT's foundation. Looting Bots was part of its beginnings, and Questing Bots inspired the quest-routing concept without any code being reused. Those contributions deserve clear credit, however much ORBIT has changed since.

**ORBIT wouldn't exist without AI, or without the work modders did long before these tools existed.** AI learns from human-created material, including publicly available code. I don't know which specific mod repositories were in its training data, but I want to acknowledge the people who built and shared the knowledge these tools draw on.

For ORBIT's new systems, I've taken care not to copy code from other mod repositories. The reused Phobos foundation and credited contributions remain openly acknowledged.

That experience changed how I approach sharing my work: check permissions first, be clear about what comes from other projects, and own my mistakes. The credits are part of that history.

**ORBIT 3.0** [the SPT 4.1 version] **is a very different mod from its first release.** Everything has been rebuilt except Phobos's advection system, and many custom features have been added along the way. Please judge ORBIT for what it is today, rather than for its first version or how it started.

## Credits & support

- **[Phobos](https://discord.com/channels/875684761291599922/1337131427803955200) by [Janky](https://sp-mod.com/user/72916/jankytheclown):** ORBIT's advection-field cell-routing foundation, MIT-licensed and used with explicit permission.
- **[Questing Bots](https://sp-mod.com/mod/1109/questing-bots) by [danW](https://sp-mod.com/user/27632/danw):** inspiration for quest routing; no code reused.
- **[Looting Bots](https://sp-mod.com/mod/812/looting-bots) by [Skwizzy](https://sp-mod.com/user/28069/skwizzy) and [ArchangelWTF](https://sp-mod.com/user/52282/archangelwtf):** ORBIT began as a Phobos + Looting Bots merge; its loot layer has since been rewritten from scratch.
- **[SAIN](https://sp-mod.com/mod/791/sain-solarints-ai-modifications-full-ai-combat-system-replacement) by [Solarint](https://sp-mod.com/user/27463/solarint), [ArchangelWTF](https://sp-mod.com/user/52282/archangelwtf) and [DrakiaXYZ](https://sp-mod.com/user/27605/drakiaxyz):** combat AI and the personality system ORBIT uses.
- **[BigBrain](https://sp-mod.com/mod/902/bigbrain) by [DrakiaXYZ](https://sp-mod.com/user/27605/drakiaxyz).**
- **[Andrewgdewar](https://github.com/Andrewgdewar):** per-faction area-roaming percentages.
- **[tarkov.dev](https://tarkov.dev):** map renders used by the zone editor.
- **The SPT team, testers, addon authors and community:** feedback, reports, ideas and patience through all those betas.

[View Janky's Phobos authorization](https://i.imgur.com/ifGx54S.png)

Enjoying ORBIT? [Buy Chazut a coffee](https://ko-fi.com/chazut). Thank you!

[Source code](https://github.com/Chazut/ORBIT) · [SPT 4.1 wiki](https://github.com/Chazut/ORBIT/wiki) · [SPT 5 guide](README.md) · [Join the discussion](https://discord.com/channels/875684761291599922/1509314495019745451)

---

[Guide home](README.md) | [Settings](Settings-reference.md) | [Troubleshooting](Troubleshooting.md) | [Report a problem](Debug-reports-and-Raid-Review.md) | [About ORBIT](About-ORBIT.md)
