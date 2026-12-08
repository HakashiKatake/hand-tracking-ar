# Hand Tracking AR

A markerless Android AR game made in Unity. Show an open palm to summon a Poké Ball, flick to throw it, and use the joystick to walk or fly with Charizard. Close your hand while Charizard is out to recall him through a beam.

## Phone demo

[![Watch the 27-second Android gameplay demo](docs/demo-preview.jpg)](docs/demo.mp4)

[Watch or download the original MP4](docs/demo.mp4)

## Open and run

1. Clone this repository and open its root folder in Unity Hub with **Unity 6000.4.10f1**. Install the **Android Build Support**, **Android SDK & NDK Tools**, and **OpenJDK** modules for that editor.
2. Open `Assets/Scenes/HandTracking.unity`. The standalone project already lists this scene in Build Profiles.
3. Select Android in Build Profiles, then build and install on an ARCore-compatible Android phone. Grant camera access when prompted.

In Unity Play Mode, hold the right mouse button to simulate a palm. Hold Left Shift with the right mouse button to simulate a grip. The on-screen Throw and Recall buttons provide another way to try the game loop.

## How it works

- **AR Foundation and ARCore** supply the camera feed and horizontal surface tracking. A throw lands on a detected surface when the aim ray hits one.
- **MediaPipe Hand Landmarker** processes camera frames on the device. A Java bridge passes hand landmarks to C#, where a short motion window detects flicks and a sustained grip confirms recall.
- **Unity Input System and uGUI** handle the joystick, ball selector, and flight controls. **URP** renders the camera feed and effects, and **glTFast** imports the models and animations.

The source for the game is in `Assets/HandAR`. The Android hand-tracking bridge and model are in `Assets/Plugins/Android/HandTracking.androidlib`.

## Credits

- Shiny Charizard model by Mariokart07, as credited in the supplied GLB. The file lists CC BY 4.0. The supplied orange textures are used for the standard variant. [Model listing](https://sketchfab.com/3d-models/shiny-charizard-official-265ec4a94c664e5eb10a238c93c44e55)
- Master Ball model and texture by Brynlea. The asset pack lists CC BY-NC-SA 4.0. [Yet Another Pokeball Pack](https://brynleabuilds.itch.io/yapp)
- Standard Poké Ball model and textures from the supplied `POKEBALLsketchfab.fbx` asset folder. Creator details were unavailable in the supplied file.
- Ball selector icons, Charizard's cry, and ball effects use third-party Pokémon assets. [PokéAPI Sprites](https://github.com/PokeAPI/sprites) · [PokéAPI Cries](https://github.com/PokeAPI/cries) · [Pokémon GO audio archive](https://github.com/Superviral/Pokemon-GO-App-Assets-and-Images)
