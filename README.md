# RumbleStudio

A Windows tool for customizing images in My Hero Ultra Rumble: loading screens, the title screen, the level up card and posters in the city.

![RumbleStudio](screenshot.png)

## What it does

- Drop images or a whole folder onto the wall, adjust them and export a `.pak` for each section.
- Editor with image and text layers, cropping, rotation and color settings.
- The preview shows the image the way it looks after texture compression.
- Every exported file is opened again and checked.
- English and German, light and dark mode.

## What it does not do

- It only swaps images. It does not touch skins, audio, animations, hitboxes, FOV or gameplay.
- It does not write anything into the game folder.
- It does not upload anything. Everything runs on your PC.

## Image filter

Sexual and pornographic images are blocked when adding them and again when exporting. Two small models run locally for this. The filter can make mistakes. Please do not remove or bypass it.

## Build it yourself

You need 64-bit Windows 10 (1809) or newer. Nothing has to be installed, the script uses the C# compiler that comes with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This creates `RumbleStudio.exe` in the same folder.

## Source overview

| File | Content |
|---|---|
| `src/MainWindow.cs`, `Inspector.cs`, `Sheets.cs`, `Stage.cs` | Interface and editor |
| `src/Painter.cs`, `Pixels.cs`, `BlockCodec.cs` | Rendering, scaling and texture compression |
| `src/PakFile.cs`, `Export.cs` | Reading, writing and checking `.pak` files |
| `src/Catalog.cs` | List of the supported textures |
| `src/Filter.cs` | Image filter |
| `res/` | Interface layout, translation, filter models and texture templates |

The comments in the code are in German.

## Credits

- Image filter models: [nsfw_model](https://github.com/GantMan/nsfw_model) and [deepghs/anime_rating](https://huggingface.co/deepghs/anime_rating). Licenses are in [res/lizenzen.txt](res/lizenzen.txt).
- `res/profiles.gz`, `posters.gz` and `trim.gz` contain technical templates based on the game's texture files, including the frame of the level up card. They belong to their respective owners.

This is an unofficial fan project. It is not affiliated with Bandai Namco or the creators of My Hero Academia. The game does not allow modifications, so using mods is at your own risk.