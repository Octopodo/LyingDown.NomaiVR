![NomaiVR Lying Down banner showing a player reclining with a VR headset and two controllers](docs/img/Thumbnail_LayingDown_NomaiVR.png)

# NomaiVR Lying Down

## Overview

NomaiVR Lying Down is a free, unofficial add-on that lets you rotate the view in Outer Wilds VR to suit a reclined or lying-down play position. The rotation moves the camera and both hands together around a head pivot. The mod captures that pivot when adjustment starts from the neutral orientation and again when the VR rig is rebuilt.

![Example of rotating the view, camera and both hands around the head pivot for reclining play](docs/img/Mod_objective_LayingDown_NomaiVR.png)

## Features

- Adjust and lock pitch, yaw and roll with a two-handed steering-wheel gesture.
- Set the rotation speed and smoothing in the in-game mod options.
- Invert any axis independently in the in-game mod options.
- Return all three axes to the neutral orientation with a double tap.
- Keep the camera and hands in sync with 6DOF tracking.
- Adjust the same view rotation from the cockpit or the map.
- Carry the view rotation across scene changes and loop resets within the same game session.

## Requirements

- Outer Wilds for PC. Echoes of the Eye is optional.
- [Outer Wilds Mod Manager](https://outerwildsmods.com/mod-manager/), [OWML](https://github.com/ow-mods/owml) and [NomaiVR](https://github.com/Raicuparta/nomai-vr).
- A Meta Quest PCVR connection that exposes both Touch controller thumbrest sensors to SteamVR.

## Controls

### Adjust the view

Hold the controllers apart as if gripping a steering wheel and rest both thumbs on the capacitive thumbrests. Tilt both wrists together for pitch, move one hand forward and the other back for yaw, or raise one hand and lower the other for roll. Lift either thumb to lock the view.

![How to adjust pitch, yaw and roll with both controllers and lock the view by lifting either thumb](docs/img/Usage.png)

### Recenter the view

Keep both controllers still and your left thumb on its thumbrest. Tap the right thumbrest twice quickly.

![How to reset pitch, yaw and roll by keeping the left thumb in place and double-tapping the right thumbrest](docs/img/recenter.png)

### Rotation options

Under **NomaiVR Lying Down** in the in-game mod options, adjust **Rotation Speed (%)** from 25% to 300% to control how far the view turns per degree of movement. It defaults to 100%. **Rotation Smoothing (ms)** ranges from 0 to 250 ms and defaults to 80 ms. A higher value reduces abrupt changes and adds some lag. Set it to 0 for an immediate response. **Invert Pitch**, **Invert Yaw** and **Invert Roll** reverse controller input independently. These settings apply to the steering gesture.

The thumbrests are touch surfaces separate from the sticks and face buttons. NomaiVR already uses the left grip and trigger for grabbing, roll mode, downward thrust and pinch. This add-on uses two spare touch inputs so the default exploration, flight and tool actions keep their bindings. [NomaiVR's Oculus Touch bindings](https://github.com/Raicuparta/nomai-vr/blob/2.10.0/Unity/Assets/StreamingAssets/SteamVR/oculus_touch.json)

## Installation

1. Install OWML and NomaiVR through Outer Wilds Mod Manager.
2. Download **LyingDown.NomaiVR.zip** from [Releases](https://github.com/Octopodo/LyingDown.NomaiVR/releases). In Mod Manager, use **Install From** with the release ZIP URL. For manual installation, extract the included **LyingDown.NomaiVR** folder into **%APPDATA%\OuterWildsModManager\OWML\Mods**.
3. Connect the headset to SteamVR, select the default Oculus Touch binding, and start the game from Mod Manager.

## Compatibility

The project has been built against **NomaiVR 2.10.0** and **OWML 2.16.3**. Gameplay and thumbrest detection still need validation on connected Quest hardware. Thumbrest support depends on what the PCVR connection passes to SteamVR.

If you use a custom SteamVR binding, assign **Lying Down: Left Thumb Rest** and **Lying Down: Right Thumb Rest** to the corresponding touch inputs. The add-on generates its extended SteamVR manifest and bindings in its own mod folder.

## Building from source

Install the .NET SDK, the .NET Framework 4.8 Developer Pack and NomaiVR. Build from the repository root in PowerShell.

```powershell
dotnet build .\NomaiVRLyingDown.csproj -c Release
```

The build writes to **bin/Release/net48**. Copy **NomaiVRLyingDown.dll**, **manifest.json** and **default-config.json** into **OWML/Mods/LyingDown.NomaiVR** to install a local build. If your installation uses different paths, pass **-p:OwmlDir=…**, **-p:NomaiVrDir=…** and **-p:GameManagedDir=…** as needed. **GameManagedDir** points to the game's **OuterWilds_Data/Managed** folder.

Run **.\scripts\package.ps1** to build and create **dist/LyingDown.NomaiVR.zip**. The GitHub Actions **Create Release** workflow attaches the ZIP to a draft release and links to it in the run summary. Sign in with write access to review the draft.

For a new release, update the version in **manifest.json**. The build and release tag both use that value.

## Credits and License

Thanks to Raicuparta, Artum and the NomaiVR contributors, and to the OWML and Mod Manager teams.

The mod's source code is licensed under the [MIT License](LICENSE). Third-party artwork, trademarks and game material retain their respective rights. This fan project is independent of Mobius Digital and the NomaiVR team. [Mobius Digital Fan Content Policy](https://www.mobiusdigitalgames.com/fan-content-policy.html)
