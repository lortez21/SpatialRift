# Spatial Rift — MR Main Menu UI Kit

Each visual element is supplied as a separate transparent PNG. Assemble them in a Unity World Space Canvas.

## Files

- `Logo_SpatialRift.png` — stylized title logo.
- `Shard_Blue.png`, `Shard_Purple.png`, `Shard_Red.png` — independent logo ornaments for animation and glow.
- `Panel_MainMenu.png` — complete outer container for the main menu.
- `Panel_Settings.png` — complete outer container for the settings screen.
- `Panel_Background.png` — optional wide reusable panel.
- `Settings_Row_Background.png` — inset container behind one settings label and slider.
- `Logo_Rift_Backdrop.png` — separate three-color energy and orbit effect behind the title.
- `Button_Idle.png`, `Button_Hover.png`, `Button_Pressed.png` — pixel-aligned button states without baked text.
- `Slider_Track.png`, `Slider_Fill.png`, `Slider_Handle.png` — independent slider layers; the handle is the compact ring from the approved concept.

## Unity assembly

- Import PNG files as `Sprite (2D and UI)` with alpha transparency enabled.
- Keep button labels and settings labels in TextMeshPro: `START`, `SETTINGS`, `EXIT`, `BACK`, `SOUND EFFECTS`, `MUSIC`.
- Use the same button prefab for every button and swap the three button-state sprites, or use `Button_Hover.png` and `Button_Pressed.png` from an Animator.
- Build each volume slider from the track, fill, and handle sprites so the fill can change at runtime.
- Place `Logo_Rift_Backdrop` behind the title. Place the three shards above that backdrop as separate children of `LogoRoot`; animate them independently with subtle float, pulse, and colored glow.
- Use `Panel_MainMenu` and `Panel_Settings` as the large containers shown in the approved concept. Use two instances of `Settings_Row_Background` inside the settings panel.
- Configure 9-slice borders for the panel and button sprites before resizing them.
