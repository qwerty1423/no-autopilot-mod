# Changelog

## [Unreleased]

## [6.1.2]

- fix rewired log spam on game start

## [6.1.1]

- patch for 0.35

## [6.1.0]

### Added

- minimap height and width settings
- minimap auto zoom
- setting to hide unit markers that are under the minimap

## [6.0.1]

### Fixed

- autothrottle will now be disabled when the aircraft is on the ground

## [6.0.0]

### Added

- HMD announcements
- level change
- track and nav hold binds

### Changed

- renamed course to track, this will probably break mods that depend on this mod.

### Fixed

- autoland taxi doesn't spin around on servers anymore and will work properly
- null checks

## [5.6.0]

### Added

- config to set GCAS Chevron placement

### Fixed

- autopilot not accounting for wind

## [5.5.3]

### Fixed

- autoland
- hud elements not displaying with fuel and throttle gauges disabled

## [5.5.2]

### Fixed

- patch for 0.34
currently the autoland is not working.

## [5.5.1]

### Fixed

- minimap patch slowing the game down by ~5 fps when enabled.

## [5.5.0]

### Added

- config to save map position
- yaw control
- container build script thing
- some sounds for the autopilot

### Changed

- some pid tuning
- default pid values are now all json, so config regeneration can be reduced
- fuel time and range is smoothed better now

## [5.4.0]

### Added

- individual aircraft pid tuning
- default pid profiles for most aircraft
- configurable automatic config regeneration
  
  it will now back up your current config if it is outdated, and then regenerate it

  custom profile and backup directory is `.../Nuclear Option/BepInEx/config/NOAutopilot`

## [5.3.0] 2026-05-12

### Added

- minimap config
  
  the minimap can now become a... map, if you want it to.

## [5.2.0] 2026-04-27

### Fixed

- plane shaking on autopilot engage
- gcas pushing the plane into water

### Added

- basic gain scheduling
  (I think this is supposed to be the job of the fbw, but fbw doesn't do it well enough so the plane would shake in the past with fixed pid gains.)
- a way to lock map position or map zoom independently of each other

### Changed

- roll controller is now cascaded

## [5.1.2] 2026-04-18

### Fixed

- autothrottle for 0.33.2

### Added

- better pid controller from [mechjeb](https://github.com/MuMech/MechJeb2/blob/dev/MechJebLib/Control/PIDLoop2.cs), and a bunch of config to go with it.
- readme, changelog, and signature in the 7z.

### Changed

- pid config is more compact
- pid terms now in standard form, to convert from the old parameters:

  $`K_p = K_p`$

  $`T_i = \frac{K_{p}}{K_{i}}`$

  $`T_d = \frac{K_{d}}{K_{p}}`$

  you can zero $T_i$ for infinity, for cases where $K_i$ was 0.

## [5.0.1] 2026-04-16

### Fixed

- altitude for autopilot not updating in third person

## [5.0.0] - 2026-04-14

### Fixed

- issues with 0.33
- guiclip thing

### Changed

- the code is hopefully nicer to look at now (but probably no better tbh)
- vspeed > angle loop terms changed to P: 2, I: 1, D: 2
- angle > stick loop terms changed to P: 0.03, I: 0.01, D: 0.02
- course > roll loop terms changed to P: 1, I: 0.03, D: 0

## [4.17.4] - 2026-03-03

### Fixed

- hud overlay not being destroyed on respawn
- autopilot keybinds still working when using chat

### Added

- right shift as additional modifier for waypoints (so that you can use waypoints without increasing throttle hopefully)

## [4.17.3] - 2026-03-02

### Changed

- vs>pitch pid terms for better altitude hold when banking
- course pid terms

## [4.17.2] - 2026-02-28

### Changed

- pid derivative stuff
- speed pid terms

## [4.17.1] - 2026-02-27

### Fixed

- color of als on hud not being configurable
- unit icons disappearing permanently after als (they will still disappear when gear is down, but this is normal behaviour)

## [4.17.0] - 2026-02-25

### Added

- autoland

### Changed

- 7z instead of zip for releases

## [4.16.1] - 2026-02-13

### Added

- a separate gcas on start toggle for helicopters (defaults to false)
- another toggle for tiltwings (defaults to true)

### Changed

- gcas will now pull until level unless interrupted by pilot input
- gcas disable now leaves chevrons enabled by default

## [4.16.0] - 2026-02-10

### Added

- unload mod on error to reduce log spam? (configurable)
- fuel time format string config
- enable nav on waypoint creation toggle

### Changed

- removed most reflection
- reference dll straight from game directory
- reduced default course roll limit
- wp passed distance now 10km by default
- creating wp does not enable nav by default anymore

## [4.15.5] - 2026-02-07

### attempt to fix

- multiplayer issue on respawn

## [4.15.4] - 2026-02-07

### Fixed

- gcas symbols now not shown when radar alt is low and gear down

### Attempt to fix

- multiplayer issue on respawn

## [4.15.3] - 2026-02-06

### Fixed

- keep dll timestamp so that bepinex cache updates properly

### changed

- renamed some variables

## [4.15.2] - 2026-02-05

### Fixed

- removed binding axes with rewired
- add toggle for fuel overlay on HUD

## [4.15.1] - 2026-02-05

### Fixed

- bug fixes
- better rewired input (maybe?)

## [4.15.0] - 2026-02-05

## Added

- rewired input (for hotas, controller)
- gloc support for the gui

## [4.14.0] - 2026-02-04

### Added

- map lock function
- keyboard shortcut support

### Fixed

- hud text did not change size when setting was changed
- performance improvement (imperceptible)

## [4.13.13] - 2026-02-02

### Changed

- performance improvement for the fbw disabler
- cache for the fbw disabler
- cache for the multiplayer check
- cache for the map center/aircraft buttons

## [4.13.12] - 2026-02-02

### Added

- fbw disabler for singleplayer

## [4.13.11] - 2026-01-31

### Fixed

- restore the override indicator

## [4.13.10] - 2026-01-31

### Added

- better GCAS visuals

### Fixed

- `GetSpeedofSound()` -> `GetSpeedOfSound()`

### Changed

- use codematcher for map zoom and pan
- improve changelog

## [4.13.9] - 2026-01-28

### Added

- undo waypoint button
- increase map pan limits
- increase map zoom limits
- center map buttons
- config for nav disable on AP disengage
- copy values from GUI readout on click
- changelog

### Fixed

- waypoint distance calculation
- waypoints being created when mouse is not on the map

### Changed

- nav disable on AP disengage defaults to false
- calculation for speed ETA and fuel time

## [4.13.8] - 2026-01-23

### Added

- Settings for making autothrottle disengage when AP disengages.
- Settings for keeping the previous target altitude on reengage after stick movement or engaging AP via the key.

### Fixed

- Roll target not changing in GUI when Nav/course enabled.

## [4.13.7] - 2026-01-22

### Changed

- gcas now only triggers on buildings and terrain

## [4.13.6] - 2026-01-21

### Added

- speed keys: shift, ctrl, home, end by default

### Fixed

- bracket keys now change bank limit in nav mode

### Changed

- keys now hopefully framerate independent
- gcas now works when upside down and when it has to pull more than 5g
- hud overlay improvements

## [4.13.5] - 2026-01-20

### Fixed

- autothrottle won't jump around as much anymore
- HUD overlay now scales with window/screen size
- waypoint creation now works whenever a yellow line is not created, before it was not possible to create waypoints with anything selected on the map.

### Changed

- HUD overlay now has configurable update interval?
- some keys are now more responsive (such as quote)
- default limits reduced for extra safety (configurable)
- waypoints now update when you get near them with autopilot off so you can use them as path planner
- autothrottle is now separate from autopilot, but no keybinds for increase/decrease speed yet
- the UI is more colourful now, and shows what the autopilot is controlling
- ap disengage with stick input is now more configurable
- `private void SyncMenuValues()` changed to `public static void SyncMenuValues()`

## [4.13.4] - 2026-01-17

## [4.13.3] - 2026-01-15

## [4.13.2] - 2026-01-14

## [4.13.1] - 2026-01-14

## [4.13.0] - 2026-01-13

## [4.12.2] - 2026-01-11

## [4.12.1] - 2026-01-11

## [4.12.0] - 2026-01-10

## [4.11.5] - 2026-01-09

## [4.11.4] - 2026-01-07

## [4.11.3] - 2026-01-07

## [4.11.2] - 2026-01-06

## [4.11.1] - 2026-01-05

## [4.10.0] - 2026-01-05

## [4.9.3] - 2026-01-05

## [4.9.2] - 2026-01-01

## [4.9.0] - 2025-12-31

## [4.8.5] - 2025-12-31

## [4.8.4] - 2025-12-29

[Unreleased]: https://github.com/qwerty1423/no-autopilot-mod/compare/v6.1.2...HEAD
[6.1.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v6.1.1...v6.1.2
[6.1.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v6.1.0...v6.1.1
[6.1.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v6.0.1...v6.1.0
[6.0.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v6.0.0...v6.0.1
[6.0.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.6.0...v6.0.0
[5.6.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.5.3...v5.6.0
[5.5.3]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.5.2...v5.5.3
[5.5.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.5.1...v5.5.2
[5.5.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.5.0...v5.5.1
[5.5.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.4.0...v5.5.0
[5.4.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.3.0...v5.4.0
[5.3.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.2.0...v5.3.0
[5.2.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.1.2...v5.2.0
[5.1.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.0.1...v5.1.2
[5.0.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v5.0.0...v5.0.1
[5.0.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.17.4...v5.0.0
[4.17.4]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.17.3...v4.17.4
[4.17.3]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.17.2...v4.17.3
[4.17.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.17.1...v4.17.2
[4.17.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.17.0...v4.17.1
[4.17.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.16.1...v4.17.0
[4.16.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.16.0...v4.16.1
[4.16.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.15.5...v4.16.0
[4.15.5]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.15.4...v4.15.5
[4.15.4]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.15.3...v4.15.4
[4.15.3]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.15.2...v4.15.3
[4.15.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.15.1...v4.15.2
[4.15.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.15.0...v4.15.1
[4.15.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.14.0...v4.15.0
[4.14.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.13...v4.14.0
[4.13.13]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.12...v4.13.13
[4.13.12]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.11...v4.13.12
[4.13.11]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.10...v4.13.11
[4.13.10]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.9...v4.13.10
[4.13.9]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.8...v4.13.9
[4.13.8]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.7...v4.13.8
[4.13.7]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.6...v4.13.7
[4.13.6]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.5...v4.13.6
[4.13.5]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.4...v4.13.5
[4.13.4]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.3...v4.13.4
[4.13.3]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.2...v4.13.3
[4.13.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.1...v4.13.2
[4.13.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.13.0...v4.13.1
[4.13.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.12.2...v4.13.0
[4.12.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.12.1...v4.12.2
[4.12.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.12.0...v4.12.1
[4.12.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.11.5...v4.12.0
[4.11.5]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.11.4...v4.11.5
[4.11.4]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.11.3...v4.11.4
[4.11.3]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.11.2...v4.11.3
[4.11.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.11.1...v4.11.2
[4.11.1]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.10.0...v4.11.1
[4.10.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.9.3...v4.10.0
[4.9.3]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.9.2...v4.9.3
[4.9.2]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.9.0...v4.9.2
[4.9.0]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.8.5...v4.9.0
[4.8.5]: https://github.com/qwerty1423/no-autopilot-mod/compare/v4.8.4...v4.8.5
[4.8.4]: https://github.com/qwerty1423/no-autopilot-mod/commits/v4.8.4
