# Household Seek Cooldown (Cities: Skylines II)

A small code mod that stops an endless **home-search loop** that can make the simulation of a large,
full city crawl, even when FPS is fine and the game speed buttons stop having any effect.

Tested with game version **1.7.0f1**.

## Symptoms

- The simulation is slow, and 2× / 3× speed makes little or no difference, while FPS is fine.
- In developer mode (`-developerMode`, Home key) the **Pathfind** tab shows:
  - `Simulation frame margin: ... Slowing down (0.25x)` or similar
  - many `Pending queries`
  - `HouseholdFindPropertySystem` / `CurrentLocation -> FindHome` at the top of *Top 20 queries*, with an
    average graph traversal of around 10% or more per query
- Residential demand is at maximum and there are very few free homes
  (ECS Components tab, filter `PropertyOnMarket`: very low count for the city size).

## Cause

Households periodically look for a better home. When a household that **already has a home** runs a
home search, but every home the search found has been taken by the time the result is processed, the
game neither moves the household nor ends its search. It stays a property seeker and searches again on
its next turn. The cooldown between searches only applies to households **without** a home.

In a full city with very few free homes, up to 128 households per update chase the same few vacancies.
Nearly all of them miss and immediately search again. Because free homes are scarce, every search also
covers a large part of the road and path network before it finds any. The pathfinder cannot keep up, and
the game slows the simulation down until it does.

Building more housing does not help if demand is at maximum: newcomers fill the new homes at once.

## What the mod does

Just before the game's household home-search system runs, the mod looks at households that

- have a valid home,
- are still flagged as looking for a home,
- have no search in progress, and
- have **completed a search since it last saw them**.

Those are exactly the households caught in the loop. The mod switches their "looking for a home" flag off.
They get **one** search each time the game decides they want to move (the game's own random chance,
typically about 0.5–2 times per game day) instead of searching again and again.

Homeless households, newcomers without a home, households moving away, tourists and commuters are not
touched. Nothing is written into the save game; removing the mod restores the original behaviour.

## Results (one 107k city, same laptop, Performance power mode)

| | Without mod | With mod |
|---|---|---|
| Home searches per game minute | ~630 | ~69 |
| Smooth speed (dev panel, 1×) | 0.20–0.31 | ~0.8–0.9 |
| Game minutes per real minute | ~4–9 | ~16–17 |
| Pending pathfind queries | up to ~750 | ~13–30 |
| #1 pathfind requester | home searches | ordinary citizen trips |

## Settings

**Options → Household Seek Cooldown → Diagnostics → Enable diagnostics** (off by default).

When on, the mod counts home searches by kind of household (valid home, invalid home, no home, homeless,
moving away, tourist/commuter) and writes a report about every 22 game minutes to
`%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Logs\HouseholdSeekCooldown.log`.
The fix works the same whether diagnostics are on or off.

## Install

1. Build the mod (see below), or use a release DLL if one is provided.
2. Copy `HouseholdSeekCooldown.dll` to
   `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\HouseholdSeekCooldown\`
3. Start the game. The log `Logs\Modding.log` should show `Loaded HouseholdSeekCooldown`.

To uninstall, delete that folder.

## Build

Requirements: the .NET SDK (8.0 works) and an installed copy of Cities: Skylines II.

```powershell
dotnet build -c Release
```

The project references the game's DLLs from
`C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed` by default.
If your game is elsewhere:

```powershell
dotnet build -c Release -p:ManagedDir="D:\SteamLibrary\steamapps\common\Cities Skylines II\Cities2_Data\Managed"
```

The output is `bin\Release\HouseholdSeekCooldown.dll`. It is a plain managed mod (no Burst code), so the
official modding toolchain is not required.

## Notes

- This changes game behaviour slightly: a household with a home no longer retries straight away after a
  search in which every home it found was already taken. In practice it still moves when it next wants to.
- A future game update may change how home searches work. If home searches are back at the top of the
  Pathfind tab after an update, the mod may need adjusting, or may no longer be needed.
- Not affiliated with Colossal Order or Paradox Interactive.

## Licence

MIT. See [LICENSE](LICENSE).
