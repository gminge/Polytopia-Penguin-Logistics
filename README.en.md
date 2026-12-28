# Penguin Logistics · 企鹅物流

[简体中文](README.md) · **English**　|　[Installation](#installation) · [Your first game](#your-first-game) · [Operator guide](#operator-guide) · [FAQ](#faq)

Penguin Logistics from *Arknights* is now delivering across the Square in **The Battle of Polytopia**. Start with Texas and two crates of apples, grow a delivery depot into a city, and send Exusiai to cover the front while Emperor takes to the sea in a Juggernaut.

This unofficial mod adds Penguin Logistics to the Special Tribes roster. When you pick the tribe, eight operators and Emperor take the place of nine familiar units. Other tribes keep their usual units and tech trees.

<p align="center">
  <a href="docs/land.png"><img src="docs/land.png" width="49%" alt="The full crew among red and white depots, apple crates and foxes with backpacks"></a>
  <a href="docs/fleet.png"><img src="docs/fleet.png" width="49%" alt="Eight individual rafts and Emperor leading the fleet"></a>
</p>

*These test boards show the full roster. In a new game, you start with Texas alone.* [See all seven monuments](docs/monuments-0.3.png) · [Listen to the tribe theme, Neon Dispatch](music/Neon-Dispatch.mp3)

## Installation

**Mod v0.8.1** · Steam build `2.18.3.16970` · [PolyMod 2.0.0](https://github.com/PolyModdingTeam/PolyMod/releases/tag/v2.0.0) / [2.0.2](https://github.com/PolyModdingTeam/PolyMod/releases/tag/v2.0.2) · Local single-player

Tested on Linux x86-64. Windows is untested. **Before updating, back up your saves and keep the package you started each match with.** Version 0.8.1 stores the theme as a separate WAV inside the same mod package. You still install just one file. Use the original package for matches started on 0.8.0.

Download **PenguinLogistics.polymod** from [GitHub Releases](https://github.com/gminge/Polytopia-Penguin-Logistics/releases). The source ZIP is for building the mod yourself. You can [launch directly on Linux](#launch-from-source-on-linux) or [build a package](#build-a-package-from-source) for manual installation.

### Install a mod package

1. Set up the loader using the [PolyMod installation guide](https://github.com/PolyModdingTeam/PolyMod#installation).
2. Put `PenguinLogistics.polymod` in the `Mods/` folder inside your game directory. Leave the package intact and keep only one copy of Penguin Logistics there.
3. Launch the game through PolyMod and [pick the tribe](#your-first-game).

### Launch from source on Linux

Install the Steam edition and sign in to Steam. You’ll need Python 3, .NET SDK 8 or later, `bash`, `curl`, `unzip`, `flock` and `sha256sum`. Run the launcher from the repository root.

```bash
bash play-linux.sh
```

The script builds the package if it’s missing, downloads and verifies BepInEx 6.0.0-be.794 and PolyMod 2.0.0, then runs the game in a separate `.play-linux/` directory. The first launch needs an internet connection and takes extra time to generate the game’s interop assemblies. You can still launch the unmodified game from Steam.

The script accepts only game build `2.18.3.16970`. If your Steam library is elsewhere, point `POLYTOPIA_DIR` to the directory containing `Polytopia.x86_64`.

```bash
POLYTOPIA_DIR="/path/to/The Battle of Polytopia" bash play-linux.sh
```

### Build a package from source

Run this command from the repository root with Python 3 and .NET SDK 8 or later. Rebuild after changing code, art or music.

```bash
python3 build.py
```

The output is `dist/PenguinLogistics.polymod`. [Install the package](#install-a-mod-package) or run the Linux launcher again. The launcher reuses the existing package.

## Your first game

1. Choose **New Game → Domination**. Find Emperor’s white cap and sunglasses under [Special Tribes](docs/tribes-0.2.1.png), then choose [Penguin Logistics → Pick](docs/tribe-0.2.1.png). Linux automatically selects the blue **Night Shift** skin.
2. You start with **Organization**. Harvest the two apple crates near your capital to level it up while Texas scouts ahead.
3. On turn 2, before moving Texas, click the [star bubble](docs/ready-0.3.png) above her to cast **Sword Rain**. You get 1 star even if no enemies are nearby. If you want to keep exploring, save the charge for later.

[Skill bubbles disappear](docs/team-move-0.3.png) when you select a unit so you can click the tiles behind them. You can still use the [action bar at the bottom left](docs/skill-0.3.png). The [number on a gray button](docs/spent-0.3.png) counts down the turns until the skill is ready. Capture and promotion icons take priority.

## Operator guide

The five active skills start charging when you recruit the operator. Each holds one charge until you use it, then starts recharging. Four skills cost the operator’s action and must be used before moving or attacking. Exusiai can activate **Overload** for free, even after moving, as long as she hasn’t fired yet.

| Character | Replaces | Stars | Charge | Ability |
| --- | --- | ---: | --- | --- |
| Texas | Warrior | 2 | 2 turns | **Sword Rain** hits visible enemies on all eight adjacent tiles at 1 ATK and earns 1 star. |
| Lappland | Rider | 3 | Passive | Move 1, attack at range 2 to **silence** the target, then move up to 2 more tiles. |
| Exusiai | Archer | 3 | 2 turns | Attacks twice per turn. Activate **Overload** before the first attack to fire two shots per attack. |
| Croissant | Defender | 3 | Passive, 3 turns | **Magnetic Shield** automatically blocks one damaging hit, then recharges. |
| Sora | Mind Bender | 5 | Passive | Keeps Heal and Convert. **Inspire** gives your units on the surrounding 12 tiles +0.5 ATK and +10% max HP while in range. |
| Bison | Swordsman | 5 | 2 turns | **Guard** gives Bison and your adjacent operators +0.5 DEF until each takes one enemy hit. |
| Lemuen | Catapult | 8 | 3 turns | **Double Shot** fires up to twice at random visible enemies anywhere on the map. Each shot uses 4 ATK. |
| Mostima | Knight | 8 | 3 turns | Normal attacks deal half damage as splash. **Stasis** hits visible enemies on the surrounding 12 tiles at 1 ATK and reduces their movement by 1 next turn. |
| Emperor | Giant | — | — | Pick the Super Unit reward when leveling up a city. Emperor’s Juggernaut keeps **Stomp** and gains **Dash**. After sailing, it deals splash damage to adjacent enemies and can then attack one target. Emperor loses Dash on landing. |

<details>
<summary>Base stats for all nine characters</summary>

| Character | HP | ATK | DEF | Movement | Range |
| --- | ---: | ---: | ---: | ---: | ---: |
| Texas | 10 | 1 | 2 | 1 | 1 |
| Lappland | 10 | 2 | 1 | 1 → 2 | 2 |
| Exusiai | 10 | 1 | 1 | 1 | 3 |
| Croissant | 15 | 1 | 3 | 1 | 1 |
| Sora | 10 | 0 | 1 | 1 | 1 |
| Bison | 15 | 3 | 3 | 1 | 1 |
| Lemuen | 10 | 3 | 0 | 1 | 3 |
| Mostima | 10 | 3 | 1 | 3 | 1 |
| Emperor | 40 | 5 | 4 | 1 | 1 |

Each of the eight regular operators boards a personal raft at a port. Scouts, Bombers and Rammers follow the usual naval rules. The original operator returns on landing.

</details>

<details>
<summary>Attack combinations and skill ranges</summary>

- **Lead with Lappland, then fire with Exusiai.** [Silence](docs/lappland-silence-0.3.png) immediately prevents the target from attacking or retaliating against units controlled by Penguin Logistics until the end of the target’s next turn. It can still move and fight other tribes. Lappland can [retreat after attacking](docs/lappland-escape-0.3.png).
- Exusiai has 3 tiles of sight, attack range and [icebreaking range](docs/exusiai-ice.png). She can move before activating [Overload](docs/exusiai-overload.png) and [switch targets between attacks](docs/exusiai-second.png). Each shot can draw retaliation. A burst ends if either combatant dies. Breaking ice spends her action.
- **Sword Rain, Double Shot and Stasis** use the normal damage formula, never trigger retaliation and respect peace treaties. Lemuen can hit the same enemy twice. If the first shot kills its target, the second picks from the remaining enemies.
- **Stasis and Inspire** cover the eight adjacent tiles plus the four tiles exactly two steps north, south, east or west. Both exclude the center. The movement penalty from Stasis doesn’t stack or reduce movement below zero.

</details>

<details>
<summary>How Inspire, Guard and Magnetic Shield work together</summary>

Put Croissant in Sora’s aura and have Bison cast Guard from an adjacent tile. At full health, Croissant goes from 15 to 17 HP and gains 0.5 DEF. Both bonuses can coexist with her [Magnetic Shield](docs/croissant-ready.png).

- **Inspire** grants temporary HP equal to 10% of base max HP, rounded up. Overlapping auras count once. [Leaving all auras](docs/aura-out.png) removes the bonus without killing a wounded unit.
- **Guard** adds defense after terrain and city bonuses. It also reaches operators aboard ships. Retaliation and splash damage can consume it. Compare Texas [before a hit](docs/aura-dual.png) and [afterward](docs/aura-hit.png) to see Guard disappear while Inspire stays active.
- **Magnetic Shield** can block retaliation, splash and freeze damage. The freeze status still applies. If the first shot of a burst triggers the shield, it also consumes Guard. [The shield starts recharging](docs/croissant-block.png) and the second shot resolves normally.

</details>

## FAQ

**Why did the game start in Boot Camp?** A fresh profile can open the tutorial. Collect the starting stars, then choose **Settings → Exit to Menu** and start a new game.

**Why does my save say `Signature mismatch`?** Changing packages can fail PolyMod’s signature check. Restore the exact package you used to start the match. All versions of the Linux launcher share `.play-linux/PersistentData/`. For example, to resume a 0.8.0 game, put the original package at `dist/0.8.0/PenguinLogistics.polymod` and run `bash play-linux.sh --v0.8.0`.

**What if the Linux launcher crashes?** The loader can crash during initialization. The script retries up to three times for exit codes 134 and 139 only before the mods finish loading. If it still fails, check `.play-linux/launch.log` and `.play-linux/BepInEx/LogOutput.log`. Remove personal information and save data before sharing a report.

**How do I turn off the music?** Disable **Tribe Music** in **Settings**. Both the default and Night Shift skins use *Neon Dispatch*, which comes with the mod.

**Which languages are available?** The mod includes English and Simplified Chinese text. Chinese display depends on the game’s language and font support. Testing used the English interface.
