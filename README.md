# RumbleStudio

A Windows tool to put your own images into My Hero Ultra Rumble: loading screens, title screen, level up card, nameplates and the posters in the city.

![RumbleStudio](loading-screens.png)

![Nameplates](nameplates.png)

## Why I made this

I couldn't find a custom exporter for this. If you wanted your own image in the game, you had to ask another modder to put it in for you, and sometimes you wait really long for that.

With this tool you can do it yourself. It's not completely perfect, but if you want to make your own stuff without relying on others, this is for you.

## How to use it

1. Pick a section and drop your images in. Empty slots show the original image, so you know what you are replacing.
2. Move, crop or edit them if you want.
3. Click Export. You get a `.pak` file for each section.

The tool only swaps images. It doesn't change skins, audio, animations, hitboxes, FOV or gameplay. It doesn't write into the game folder and doesn't upload anything.

Sexual images are blocked by a filter that runs on your PC. It can make mistakes. Please don't remove it.

## Build it yourself

You need 64-bit Windows 10 (1809) or newer. You don't have to install anything.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This creates `RumbleStudio.exe` in the same folder. The comments in the code are in German.

## Credits

- Image filter models: [nsfw_model](https://github.com/GantMan/nsfw_model) and [deepghs/anime_rating](https://huggingface.co/deepghs/anime_rating). Licenses are in [res/lizenzen.txt](res/lizenzen.txt).
- `res/profiles.gz`, `posters.gz` and `trim.gz` contain templates based on the game's texture files, including the frame of the level up card. They belong to their owners.
- `res/plates.gz` contains empty templates for the nameplates. `res/originals.bin` contains small previews of the original game images. They are only shown in the app and never exported. They belong to their owners.

This is an unofficial fan project and has nothing to do with Bandai Namco or the creators of My Hero Academia. The game doesn't allow mods, so you use them at your own risk.