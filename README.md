# Backseater & Pilot Radio

**A back seat worth sitting in.** Backseater is a free mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/) that lets you and your friends fly one aircraft together. Every seat has a job, its own cockpit screens and a radio that sounds like the real thing.

Directed by me, but vibe coded with Claude. I have no idea how to code and I am not even gonna try and convince you otherwise. I just gave the direction I wanted to go in and the AI wrote the code. That said, the mod has been tested along the way and has been actively used in a multiplayer environment by me and my buddies. [More on that below](#how-its-made).

![In the Vagrant's back seat, in flight: the map, the target list and the flight page](images/vagrant-back-seat.png)

![The crew window: the aircraft from above, with a job list for each seat](images/crew-window.png)

> **First public version,** for game version 0.35.4. Expect rough edges and expect a whole lot of stuff to break when an update gets pushed. This mod changes a lot of things and goes deep into code, so it is fragile. See [Limits, bugs, issues, etc.](#limits-bugs-issues-etc).

**In the works:** full cockpits for every crew seat, and pings on the map. [Have a look](#whats-next).

## Why would I even want to fly together?

Well, if you are like me, it's hard to do two things at once. The pilot, obviously, has to do everything and in some of these planes, there are other seats that are just empty. So why not bring a friend? With Backseater:

- **The pilot** can keep their eyes outside and fly.
- **The WSO (Weapon Systems Officer) or copilot** finds targets, locks them and fires, with their own list of targets.
- **The gunner** aims a turret by hand and fires.
- **The specialist** in the back of the Medusa has a whole sick setup where they can jam enemy radars and the missiles coming at you.

Everybody sits in the same cockpit, sees the same screens (If you crane your neck enough to see), feels the same G and shares the rewards from in game actions.

## What's even in this thing?

TL;DR [FEATURES.md](FEATURES.md)

### Dish Out Roles!
The Pilot is in command. They get in a plane, then press **F5** and suddenly the aircraft is in front of you! Through our snazzy little UI, you then drag and drop what roles you no longer want to worry about to your friends! Drag flying, countermeasures, jammers, radars or any single weapon onto a seat occupied by your friends. Or deal everything at once: **Pilot has all**, **Crew fights** or **Even split**. Crew members can ask for a job too, and the pilot will only have to respond with a single key press.

### Blender Modeled cockpit screens in 13 crew seats
All ten of the game's aircraft with crew seats have modeled screens now. Where the cockpit had no screen for the crew, there's a new monitor on its own mount. This was all designed in Blender and we really tried to keep it in tone with how the game looks now, it's rough around the edges, but functional. Through it, you get your own map, a list of targets, the target camera, flight instruments and a SYS page that says who is in control of what currently.

![The map page and the target list](images/map-and-targets.png)

**Everyone aboard sees the same thing.** So if you look across the cockpit, you can screen peek your friend's stuff and actually see what they have on it.

### A specialist's station? What does that mean?
The Medusa's back seat is kind of like a workplace of its own: it gets the largest map screen available in the mod, a big tracking page as well as a special jammer page all right next to each other. A cool feature we added is that you can now select two targets at once and jam them together. You can also point your jammers to incoming missiles and disable them (sometimes), because of course some missiles are literally designed to come after your radar signals, so not much you can do about that.

![The specialist's map, tracking page and jammer page](images/specialist.png)

### Know what your gun can hit and not hit.
Pretty early on we realized that it was a pain trying to find the dead zone of the cannons on the gunships. So, in the Chicane and in the Tarantula's WSO seat, the CAM page shows you what's up. It literally says whether the gun has line of sight, if it's clear of obstructions, too far away, or how many degrees the target is out of reach. All helpful information to make your gunship more effective.

![The gun page, once with a clear shot and once with the target out of reach](images/gun-page.png)

### Communications! Pilot Radio is a completely built in VOIP system that sounds like actual radio chatter!
You can now talk to your whole team in game! (Or only to the people in your aircraft.) Calls get noisy with distance, low altitude and hills in between. The others hear your cockpit, your gun and your missiles behind your voice, and when you're shot down in the middle of a call, it ends in static.

![The radio with its two volume knobs and the list of players](images/radio.png)

Take the radio out with **U** and you can pick your microphone and see if it's too loud (**MIC**), or turn the wheel over a friend's name to make them louder or softer (**PLAYERS**). Only you hear the difference.

### Sound like you're wearing a helmet
In a jet, you can turn on a helmet sound: engines, wind and guns get muffled, with a rush of air over them. You can also turn on your own breathing in the mask, and it gets harder when you pull G. Both are off until you turn them on: **U**, then **SETTINGS**.

### One crew, together!
- **Shared Rewards:** half of a crew kill goes to the pilot, and the rest is split evenly between everyone else aboard. The host has to switch this on in **F5** first.
- **Shared G-Force and Stamina:** when the pilot pulls too hard, the whole crew greys out together. Tragic.
- **Shared supplies:** charge, fuel, ammunition and countermeasures are the same on every PC and constantly kept in sync. **You may notice it flicker up or down, that's just it staying in sync with the pilot.**
- **Shared targets:** brackets on your HUD show what the others have locked, and if you are the pilot, pressing **O** brings their targets over onto your list.

## What's next

This is what we're working on right now. There are no dates, because I'd just be making them up, and all of it can still change.

### Up first: 1.1.0
My friends and I are testing this one right now.

**Squads!** This is tied into the radio system, but effectively it works like joining an actual squad in something like Hell Let Loose or Squad. You get a radio channel for just your group and a designation that goes in front of your name on the radio, like TACO 2. You can lock the squad so people have to request to join.

![The radio with a squad called TACO: its members with their callsigns, the other teammates, and squads to join](images/squads.png)

**Target calls!** WSOs and copilots will be able to press a button to send a notification to the pilot. It gently pulses their HUD and map to let them know you have targets in your sights.

![What the pilot sees during a target call: magenta brackets pulse around both called targets, and rings open around them on the map](images/target-call-pulse.png)

**Keybinds!** We are adding a full list of the mod's keys, with the ability to rebind every single one in one menu. So when you land in the game, press **F1** and you can rebind any and all of them. We are also adding an import/export setup, so you can save your keybinds for later if you want, or share them with your friends.

![The keybinds menu on F1: every key of the mod, with buttons to reset, export and import them](images/keybinds.png)

After that comes VR support, so you can use the crew window, the radio and the target marks inside your headset. That one needs some time on a real headset first.

### Later: full cockpits for all 13 crew seats
Right now, most crew seats get a monitor or two on top of what the game already has there. We're rebuilding every one of them as an actual cockpit, with the screens built into the dashboard, keys you can click, warning lights and your hands on the controls. Where you sit side by side with the pilot, it's one dashboard for both of you.

Same seat, same view. **Before** is what you get with the mod now, **after** is what's coming.

![The Mercator's copilot seat before and after: now there's an extra monitor at the edge, later the screens, keys and switches are built into the dashboard](images/before-after-mercator.jpg)

![The Alkyon's WSO seat before and after: now there's an extra monitor at the edge, later map, target list, keys and two small screens are built into the dashboard](images/before-after-alkyon.jpg)

All of these are from the game, but we're still working on the new ones, and we will be for a while. They won't be in 1.1.0.

### Also later: pings and marks on the map
"Over there" doesn't help anybody at 900 km/h. So we're designing marks for the map: ping a spot, or set where to move, rally, hold, attack or defend, for your squad or for the whole team. The others answer with ROGER, so you know they've seen it.

![A sketch of the map marks in the game: the page beside the map, placing a mark with two clicks, and how marks show on the HUD](images/map-marks-sketch.jpg)

This is a sketch from our own test version. We haven't settled on the look yet, but it gives you an idea of where it's going. If you have ideas for it, [open an issue](../../issues) and tell me.

## Which aircraft have multiple crew slots?

| Aircraft | Crew seats | Their screens |
| --- | --- | --- |
| AB-4 Alkyon | WSO | The aircraft's own display, and a second monitor |
| C-75 Mercator | Copilot, loadmaster | Copilot: the aircraft's own screen and a second monitor. Loadmaster: two new monitors |
| CI-22 Cricket | WSO | Two new monitors |
| EW-25 Medusa | WSO, specialist | WSO: the aircraft's own screen and a second monitor. Specialist: four screens |
| SAH-46 Chicane | Gunner | Two new monitors, with the gun page |
| SFB-81 Darkreach | WSO | The aircraft's own screen, and a second monitor |
| T/A-30 Compass | WSO | A wide panel with three screens |
| UH-90 Ibis | Copilot | The aircraft's own screen, and a second monitor |
| VL-49 Tarantula | Copilot, WSO | Copilot: the aircraft's own screen and a second monitor. WSO: two new monitors, with the gun page |
| VT-7 Vagrant | WSO | A wide panel with three screens |

The back seat of the **FS-41 Eclipse** by Aryx has them too, if you have that mod.

**NOTE:** My friends and I will expand support for other aircraft but not at request. If we do them, I will make sure the mod has support listed and made available unless mod authors don't want us to do that to their aircraft.

## Install

**Everyone who wants to fly in a crew needs the mod in the same version, and so does the host.**

### The easy way: with the mod manager

1. Get [NOMM](https://github.com/Combat787/NOMM), the Nuclear Option Mod Manager. On its [latest release](https://github.com/Combat787/NOMM/releases/latest), take the file that ends in `win-x64.msi`, or `win-x64-portable.exe` if you don't want to install anything.
2. Open it and search for **Backseater**.
3. Click **Install**. The manager can set up BepInEx for you too.
4. Start the game, go into a mission and press **F5**. If the crew window opens, you're done.

Did you put the mod in by hand before? Close the game and delete the old `Backseater` folder in `BepInEx\plugins` first. Your settings will stay!

### By hand

**First, find your game folder:** in Steam, right-click Nuclear Option, then **Manage** > **Browse local files**. The folder with `NuclearOption.exe` in it is the one you need. Close the game before you start.

**1. BepInEx (only once, it loads the mods)**
1. Download `BepInEx_win_x64_5.4.23.6.zip` from [this page](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). It's under **Assets**.
2. Open the zip and drag everything in it into the game folder. The folder `BepInEx` and the file `winhttp.dll` have to be right next to `NuclearOption.exe`.
3. Start the game, wait for the main menu, and close it again. That creates the folder `BepInEx\plugins`.

**2. Backseater**
1. Download `Backseater.zip` from the [latest release](../../releases/latest).
2. Right-click it and choose **Extract All**. You get a folder called `Backseater`.
3. Put that folder into `BepInEx\plugins`. In the end it has to look like this: `BepInEx\plugins\Backseater\Backseater.dll`
4. Start the game, go into a mission and press **F5**. If the crew window opens, you're done.

**To update,** close the game, delete the old `Backseater` folder and put in the new one. Your settings will stay!

**To remove it,** delete `BepInEx\plugins\Backseater`. It doesn't change any of the game's files.

**Nothing happens when you press F5?**
- Check that it isn't a folder inside a folder, like `plugins\Backseater\Backseater\Backseater.dll`.
- There's no file `BepInEx\LogOutput.log`? Then BepInEx isn't running, and `winhttp.dll` is probably in the wrong place.
- Take out any other crew mod. Only one can run at a time, and Backseater switches itself off when it finds another. With a second voice mod, everybody may be heard twice.

## Your first flight

1. The pilot spawns an aircraft with multiple crew seats and stays on the ground. If they are already in the air, you won't be able to join them.
2. Those who are joining, either from the tac map or from the hangar, don't spawn an aircraft of their own. They press **F5** and click **ASK TO JOIN** next to the pilot's name listed on the page. Or the pilot invites them: **F5**, then **INVITE A FRIEND** on a free seat, and the friend presses **Home** to hop right in.
3. The pilot presses **Home** on their keyboard to let them in **(They can also open F5 and click YES if they don't have a Home key on their keyboard)**, then the pilot opens **F5** and assigns roles or clicks one of the presets we have made already.
4. When the pilot starts the engines, the crew's screens will turn on.
5. In a crew seat, press **left Alt**, and now your view will move with your mouse at the center so you can freely engage with the screens and buttons. You can scroll to zoom in on a screen, you can hold right click to keep the view still while you click around, and then when you want to recenter your camera just press **left Alt** again to look ahead and it will take your mouse away too.

## Keybinds

| Key | As crew | As the pilot |
| --- | --- | --- |
| **F5** | Crew window | Crew window |
| **F6** | Next free seat | Take flight controls back from Co-Pilot |
| **Home** / **End** | Yes / no to an invite | Yes / no to whoever asks |
| **K** | Look along your gun or out of the target camera, and back | |
| **Left Alt** | Mouse on, and the view follows it. Again: straight ahead | |
| **Mouse wheel** | Zoom in on what you point at | |
| **Left Ctrl** + wheel | Map range, or next page of a list | |
| **Right mouse button** | Hold to lock camera in place | |
| **O** | Take others' targets | Take crew's targets |
| **C** | Camera page | |
| **'** | Target list | |
| **Left** / **right arrow** | Previous / next target | |
| **Right Ctrl** | Lock it, or let it go | |
| **/** | Change what the list shows | |
| **J** | Lock the nearest radar missile, to jam it (the host has to switch on Auto Jamming in **F5** first) | |
| **P** / **\\** | Jammer on or off / cycle its mode | |
| **F8** | Put a mark in the log | Put a mark in the log |

| Radio | |
| --- | --- |
| **Caps Lock** (hold) | Talk to your entire team |
| **Z** (hold) | Talk to the others in your aircraft |
| **Z** (tap) | Open intercom: it picks you up whenever you speak. Tap again to go back to holding the key |
| **U** | Take the radio out and put it away |
| **F11** (hold) | Use this to hear how you sound over radio. Good way to test if your mic works or not. It uses the mic that Windows has set as default. You can pick another one on the radio: **U**, then **MIC**. |

Your weapon, fire, countermeasure and eject keys stay as they are in the game. All keys above can be changed in `BepInEx\config\Backseater.cfg`, which appears after the first start. If the game already uses one of the keys for the screens, Backseater picks another or leaves it out. Everything is recorded in the log, so you can check yourself.

## Can someone cheat when using this?

- **Nothing here shows you more than your side should know based on normal rules.** Maps, lists and rings only have contacts that your own side tracks or has seen. What was lost stays where it was last seen.
- **The host is in charge.** Without the mod on the host's PC, there are no crews, no shared rewards and no radios.
- **If you are playing PvP, the other team will not hear you.**
- **Nothing is sent anywhere outside the match or your PC.** Logs stay on your computer, they do not save Steam IDs, network addresses or your Windows name. Everything is transparently listed and recorded on your device only.

## Limits, bugs, issues, etc.

- You can only join while the aircraft stands on the ground or on a deck, you cannot join mid flight, sorry.
- Maybe later, no promises: the Mercator's drones and cargo drops, AI crew in empty seats, jumping out of the door, and the Ibis's door gunners.
- In the Chicane and the Alkyon, crew members can leave their seat in flight, but not eject on their own. (One has a rotor over your head, the other has a single escape capsule for everyone.)
- So far it's been flown by small groups of friends, with a player as the host. Dedicated servers, public matches and packed full lobbies are untested but likely will introduce some weird effects.
- Game updates can and likely will break parts of it. When that happens, the log does a pretty okay job of listing what's wrong. I (but mostly Claude) will likely already be at work patching and fixing.

## When something goes wrong

1. Look into `BepInEx\LogOutput.log` for a line with `Off:`. It says what's in the way.
2. When something odd happens in flight, press **F8** at that moment.
3. Open an issue with what you did, what happened, and the newest file from `BepInEx\Logs` of everyone aboard. The names of players in the match are in there, so check it before you post it.

## Build it yourself! (Don't randomly use powershell commands listed on the internet... but if you insist~)

You need Nuclear Option with BepInEx 5 installed, and the .NET 11 SDK. Then run this in PowerShell, in the folder with the source:

```powershell
.\build.ps1
```

It compiles the mod against your installed game and puts the result into a `build` folder. It only reads from the game's folder. If the game isn't in Steam's usual place, add `-GamePath "C:\...\Nuclear Option"`.

## How it's made

I don't know how to code. Backseater is vibe coded, and I'd rather say so than have you think I know what the hell is going on under the hood.

- **What I did:** the ideas, the direction, the decisions, and flying it with my friends to find out what works and what doesn't.
- **What AI does:** all of the code, the monitors and other artwork, the tests and most of the text on this page. Most of it is by Claude, with cockpit monitor designs by Codex and some of the testing by Grok.
- **What that means for you:** automated checks run on every version, but no human programmer has reviewed the code. All of it is in this repository, so if you know your way around it, a second pair of eyes is very welcome.

When something breaks, tell me what happened and add your log. For questions about the code itself, you are better off asking an LLM or an actual coder who knows what's up.

## Credits

**Created by** VeggieHotBuns.

**Thank you to our beta testers:** Snacks, Revenant, Fachunks, El Bandito Dorito and Frost.

**Inspired by**
- [NOMultiCrewTogether](https://github.com/pirate0r/NOMultiCrewTogether) by Pirate0r, the crew mod we flew with first. It showed us what a crew in one aircraft can be and out of respect for his creation, we have reused none of its code.
- [NORS](https://github.com/NORehabRocket/NORS---Nuclear-Option-Radio-System) by RehabRocket: the idea that height and terrain decide how clear a radio call is. None of its code is in here.

**Uses code from**
- [Multicrew Nuclear Option](https://github.com/bslie/Multicrew-Nuclear-Option) by bslie, and [SimpleWSO](https://github.com/ItsBongus/SimpleWSO) by ItsBongus, which it is based on. Both are in the public domain (CC0 1.0). How a second player's HUD, targets and turret are tied to somebody else's aircraft follows theirs.

**Built with** [BepInEx 5](https://github.com/BepInEx/BepInEx) (LGPL 2.1) and [HarmonyX](https://github.com/BepInEx/HarmonyX) (MIT).

**AI:** all code, and nearly all artwork, text and tests. See [How it's made](#how-its-made).

## License

[MIT](LICENSE). Use the code and artwork in here for whatever you want, just keep my name and the license text with it.

Backseater is free and stays free. The game's license doesn't allow selling mods, and that goes for anything you build from this too.

---

<sub>This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.</sub>
