# RumbleStudio

A Windows tool to put your own images into My Hero Ultra Rumble: loading screens, title screen, level up card, character icons, nameplates and the posters in the city. The title screen can also be a video with sound.

![RumbleStudio](loading-screens.png)

![Video as title screen](video-title-screen.png)

![Character icons](character-icons.png)

![Nameplates](nameplates.png)

## Why I made this

I couldn't find a custom exporter for this. If you wanted your own image in the game, you had to ask another modder to put it in for you, and sometimes you wait really long for that.

With this tool you can do it yourself. It's not completely perfect, but if you want to make your own stuff without relying on others, this is for you.

## How to use it

1. Pick a section and drop your images in. Empty slots show the original image, so you know what you are replacing.
2. Move, crop or edit them if you want.
3. Click Export. You get a `.pak` file for each section.

### Video as title screen

Drop an MP4, WebM or animated GIF into the title screen section, up to 60 seconds. You can set start, end and volume, and watch it before you export. With sound on, the title screen music is off. You don't need any other program for this.

### Character icons

Pick one image per character for the select screen. The small face on the T.U.N.I.N.G. cards, in the profile and in the match stays original, but you can replace it too. You can remove the background with one click. That works best with a single character in front of a calm background.

### Change a finished mod

Click "Open mod" or drop a `.pak` into the window. The tool gets the images out, so you can swap single ones and export again. If the mod is from someone else, ask them before you post your version.

## What it doesn't do

It doesn't change skins, animations, hitboxes, FOV or gameplay. It doesn't write into the game folder and doesn't upload anything.

Pornographic images are blocked by a filter that runs on your PC. In videos it checks every frame. It can make mistakes, and it can't check sound. Please don't remove it.

## Build it yourself

You need 64-bit Windows 10 (1809) or newer. You don't have to install anything.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This creates `RumbleStudio.exe` in the same folder. The comments in the code are in German.

## Credits

- Image filter models: [nsfw_model](https://github.com/GantMan/nsfw_model) and [deepghs/anime_rating](https://huggingface.co/deepghs/anime_rating). Licenses are in [res/lizenzen.txt](res/lizenzen.txt).
- Background removal: [U-2-Net](https://github.com/xuebinqin/U-2-Net) (small version, ONNX file from [rembg](https://github.com/danielgatis/rembg)), Apache License 2.0.
- `res/profiles.gz`, `posters.gz` and `trim.gz` contain templates based on the game's texture files, including the frame of the level up card. They belong to their owners.
- `res/plates.gz` and `icons.gz` contain empty templates for the nameplates and character icons. `res/film.gz` contains the title screen files of the game that are needed for videos. `res/originals.bin` contains small previews of the original game images. They are only shown in the app and never exported. They belong to their owners.

This is an unofficial fan project and has nothing to do with Bandai Namco or the creators of My Hero Academia. The game doesn't allow mods, so you use them at your own risk.