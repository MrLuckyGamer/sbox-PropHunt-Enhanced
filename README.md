# Prop Hunt: Enhanced for s&box

**Version 1.0**

The classic Garry's Mod gamemode [Prop Hunt: Enhanced](https://steamcommunity.com/sharedfiles/filedetails/?id=1758906555), rebuilt in C# for [s&box](https://sbox.game).

Props disguise themselves as objects around the map and try to survive until time runs out. Hunters have to find them, and every wrong shot costs them health.

## Features

* **Become any prop.** Bigger props give you more health. Lock your rotation so you sit naturally with the props around you.
* **125+ taunts.** Random taunts, a searchable taunt menu, random pitch, and auto-taunts for props who stay quiet too long. Taunts are 3D, so hunters can follow the sound.
* **Five hunter weapons.** Crowbar, Pistol, SMG, Shotgun and Sniper. The Pistol and Shotgun can aim down sights, and the Sniper has a scope.
* **Flashlights.** Hunters get a real flashlight. Props get a soft light that only they can see.
* **Wrong-prop penalty and kill bonus.** Hunters lose health for shooting innocent props and get it back for every prop they find.
* **Bonus armour** for props when they're up against a big hunter team.
* **Spectating.** Freeze cam on death, then follow teammates or free roam.
* **Global and team text chat.** Switch between them with a button in the chat box.
* **Voice chat** for the whole server. Dead players and spectators can only be heard by each other.
* **Tab menu** with a scoreboard, team picker and controls guide.
* **Admin menu.** Change every setting live, control rounds and manage players.
* **Achievements and stats** tracked through sbox.game.
* **Your own avatar**, including inventory items that s&box can't load by itself.
* Auto team balance, wait-for-players and a final scoreboard after the last round.

## Controls

| Key | Props | Hunters |
|---|---|---|
| Left Click | Become the prop you're looking at | Fire |
| Right Click | Random taunt (hold Shift for random pitch) | Aim / scope |
| F4 | Random taunt | Random taunt |
| C | Taunt menu (double-click a taunt to play it and close the menu) | Taunt menu |
| R | Lock / unlock rotation | Reload |
| F | Light only you can see | Flashlight |
| 1-5 / Scroll | – | Switch weapon |
| Tab | Tab menu (hold; right-click to use the mouse) | Same |
| Enter | Chat (click **GLOBAL / TEAM** to switch) | Same |
| X | Push-to-talk voice chat | Same |

While dead: Left/Right Click cycles the players you're spectating, and Jump toggles free roam.

## Getting started

1. Open `prophunt_enhanced.sbproj` in the s&box editor (**File → Open Project**).
2. Open `scenes/prophunt_arena.scene` and press Play. It's a small test arena with cover, physics props and team spawns.
3. To play on a real map, create a game with a map selected. The game uses `scenes/prophunt_map.scene` for that.

A round needs at least one player on each team, so you'll need a friend to test with.

### Console commands

`ph_admins` only works for the host. Anyone can use `ph_spectate`.

| Command | What it does |
|---|---|
| `ph_spectate` | Toggles sitting out as a spectator |
| `ph_admins "steamid64,steamid64"` | Gives other players access to the admin menu. The host is always an admin. |

## Settings

All the `ph_*` settings from the Garry's Mod version carry over with the same names. You can set them in three ways: with the sliders when creating a game, from the console, or live from the admin menu (**Tab → Admin**). They're saved between sessions.

| Setting | Default | Description |
|---|---|---|
| `ph_round_time` | 300 | Length of each round in seconds, including the hiding time |
| `ph_hunter_blindlock_time` | 30 | How long hunters are blinded and frozen at the start of a round |
| `ph_rounds_per_map` | 10 | Rounds played before the final result |
| `ph_post_round_time` | 8 | How long the round result stays on screen |
| `ph_waitforplayers` | on | Only start rounds when both teams have enough players |
| `ph_min_waitforplayers` | 1 | Players needed on each team before a round starts |
| `ph_swap_teams_every_round` | on | Hunters and props swap each round |
| `ph_autoteambalance` | on | Even out the teams at the start of each round |
| `ph_hunter_fire_penalty` | 5 | Health a hunter loses for shooting the wrong prop |
| `ph_hunter_kill_bonus` | 100 | Health a hunter gets back for killing a prop |
| `ph_hunter_jumppower` | 1.0 | Jump height multiplier for hunters |
| `ph_prop_jumppower` | 1.4 | Jump height multiplier for props |
| `ph_prop_max_health` | 200 | Upper limit for a prop's health |
| `ph_normal_taunt_delay` | 2 | Seconds between random taunts |
| `ph_customtaunts_delay` | 6 | Seconds between taunts from the taunt menu |
| `ph_autotaunt_enabled` | on | Props taunt automatically if they stay quiet too long |
| `ph_autotaunt_delay` | 45 | Seconds of silence before a prop auto-taunts |
| `ph_tauntpitch_allowed` | on | Allow Shift + taunt to play at a random pitch |
| `ph_tauntpitch_min` / `_max` | 60 / 180 | Random taunt pitch range (percent) |

The admin menu's ranges and defaults live in `Code/Config/PhSettings.cs`. If you add a new `ph_*` convar, add it there too.

## Achievements and stats

The host tracks what happens and tells each player's own game to unlock achievements or add to stats, because s&box only lets players unlock their own.

Each name below must exist on the game's sbox.game page, or the unlock is ignored. Create the stats `props_found`, `rounds_survived`, `taunts_played`, `rounds_played` and `rounds_won`, then these achievements:

| Name | Suggested title | Unlocked by |
|---|---|---|
| `first_find` | Found You! | Find your first prop |
| `ace` | Ace | Find 5 props in one round |
| `crowbar_kill` | Up Close and Personal | Find a prop with the crowbar |
| `long_shot` | Long Shot | Find a prop from 1500+ units away |
| `guilty` | Guilty Conscience | Die from the wrong-prop penalty |
| `first_survival` | Still Standing | Survive a round as a prop |
| `untouched` | Untouchable | Survive a round as a prop without taking a hit |
| `last_prop_standing` | Last One Standing | Be the only prop left alive when the props win |
| `quick_change` | Quick Change Artist | Change disguise 15 times in one round |

The code is in `Code/Game/PhAchievements.cs`.

## Making maps

* **Spawn points:** add `SpawnPoint` components. Tag them `hunters` or `props` to make them team-specific. Untagged spawn points are used by both teams.
* **Disguisable props:** any non-static `Prop` component, or a `ModelRenderer` with a moving `Rigidbody`, can be disguised as.
* **Networking:** set physics props to **Network Mode: Network Object**. Otherwise each player sees them in a different place.
* **Scene maps** work too. If the map's scene has no camera, the game adds one.

## Project layout

| Path | What's in it |
|---|---|
| `Code/Game/PropHuntSystem.cs` | Starts everything: lobby, game object and HUD. Scenes only need a world, a camera and spawn points. |
| `Code/Game/PropHuntGame*.cs` | Round state machine, teams, spawning, win checks, admin actions and team chat routing. Runs on the host. |
| `Code/Game/PhAchievements.cs` | Achievements and stats |
| `Code/Config/` | `ph_*` convars (`PhConfig.cs`), admin menu setting metadata (`PhSettings.cs`) and the taunt list (`Taunts.cs`) |
| `Code/Player/` | The player and its parts: disguise, taunts, flashlight, voice and outfit loading |
| `Code/Weapons/HunterWeapons.cs` | Hunter loadout, shooting, reloading, aiming, viewmodels and effects |
| `Code/UI/` | HUD, Tab menu, admin menu, taunt menu, chat, kill feed and spectator camera |
| `Assets/sounds/` | Taunts, round sounds and misc sounds from the original gamemode |
| `Assets/weapons/` | First-person animation graphs and weapon sounds, copied from s&box's Sandbox game |
| `tools/make_scenes.py` | Regenerates the test arena scene |

**Networking:** the host owns `PropHuntGame` and decides everything that matters: teams, health, disguises, damage, round state and taunt cooldowns. Each client simulates its own movement, camera and prop rotation, and asks the host to act through `[Rpc.Host]` calls (fire, disguise, taunt, admin actions). The host validates every request, so clients can't fake them.

## Differences from the Garry's Mod version

**Changed:**
* Props collide using a capsule sized to the prop, because that's what s&box's PlayerController uses (GMod used a box).
* Hunters and undisguised props use the player's own s&box avatar.
* The weapons are Sandbox's Crowbar, USP, MP5, Shotgun and M700, replacing the HL2 weapons.
* The admin menu is built in (Tab → Admin) instead of relying on ULX.
* There's no unstuck key (F3). s&box's physics-based player controller pushes itself out of walls and props, so players don't get stuck when they change size.
* The 5 hunter taunts that used HL2 voice lines were dropped, because s&box doesn't ship those sounds.

**Not ported:** Lucky Balls and Devil Crystals (removed on purpose), map vote / RTV, languages, the plugin system, custom player models, per-map hull modifiers, prop pickup, the SMG grenade and the Fretta gamemode changer.

## Credits

Developed by **Lucky** – [luckydev.xyz](https://luckydev.xyz)

Based on [Prop Hunt: Enhanced](https://steamcommunity.com/sharedfiles/filedetails/?id=1758906555) for Garry's Mod. Weapon models, animations and some sounds come from s&box's Sandbox game by Facepunch.

## License

All rights reserved. The source is public for reference and contributions only. You can't re-upload, redistribute or publish modified versions without permission. See [LICENSE.md](LICENSE.md).
