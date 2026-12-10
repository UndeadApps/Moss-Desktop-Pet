# Moss Desktop Pet

[Download the latest Windows build](https://github.com/UndeadApps/Moss-Desktop-Pet/releases/latest)

<img src="assets/pose-2.png" alt="Moss, a moss-green botanical dragon with a coral flower" width="210" />

Moss is a miniature botanical dragon that wanders just above the Windows taskbar on his selected monitor.

Run **Moss Desktop Pet.exe** on Windows 10 or 11. Click Moss or use the Moss icon in the notification area to feed a berry, pet, play, or put Moss down for a nap. The same menu lets you choose Tiny, Small, or Large, pause wandering, hide Moss for 15 minutes, and exit. The notification-area icon can be inside the hidden-icons arrow.

Moss hides for fullscreen windows and saves care levels locally under **%LOCALAPPDATA%\Moss Desktop Pet**. There is no installer, account, or background network connection.

## Version 1.2 monitor and startup controls

Click and hold Moss, drag him to another monitor, and release. He lands on that monitor's taskbar edge, or the bottom edge if the display has no taskbar. Moss remembers the monitor between runs and uses the primary monitor while that display is disconnected.

Select **Start with Windows** from the Moss or tray menu to launch him when you sign in. This is off by default. Keep the portable executable at its current location while startup is enabled. If you move it, toggle the option off and back on from the new copy.

## Build

Run **build.ps1** in PowerShell. It uses the .NET Framework compiler included with Windows and embeds the PNG poses and icon in the executable.
## Artwork

The built-in image generator created the four-pose atlas in **assets/moss-atlas.png**. The executable uses the cropped PNG poses with per-pixel transparency. **PrepareArt.cs** trims the neutral matte and generates the embedded Windows icon.

### Generation prompt

Use case stylized-concept. Create a high-resolution 2x2 game sprite atlas for a tiny Windows desktop virtual pet. One original creature, a round long-eared moss-green botanical dragon gecko, huge glossy amber eyes, cream chest, tiny stubby paws, curled fern-leaf tail, one coral flower behind ear and tiny bronze acorn collar, finely detailed soft plush micro-texture with clear shapes, premium hand-painted 3D toy style. Consistent silhouette and character in every frame. Four separate full-body poses in equal quadrants, exactly one character centered per quadrant, nothing touching quadrant borders: top left facing right 3/4 profile walking left feet forward, top right same orientation walking right feet forward, bottom left sitting facing front, bottom right sleeping curled with eyes closed. Keep same camera height and scale for both walking poses. Strong edges readable at 60 pixels, soft studio light. Genuine transparent background outside each character, no floor shadows, no labels, no grid lines, no text, no floating props. Leave 8 percent transparent margins inside each quadrant.

## Version 1.1 artwork and animation

The built-in image generator created **assets/moss-walk-atlas.png** and **assets/moss-expression-atlas.png**. PrepareArt.cs packs the new atlases, trims the neutral matte in the original seated pose, and generates the app icon. The flip, berry movement, breathing and drifting Zs use the same artwork with in-app animation.

### Walk cycle prompt

Reference image is an identity and texture reference for Moss, a small plush moss dragon gecko with glossy amber eyes, coral flower, green fern leaf tail and acorn collar. Produce a NEW high-resolution sprite atlas, precisely 3 columns and 2 rows, equal rectangular cells with one full tiny character per cell, for an in-place SIX frame walk cycle, all strictly facing right in the identical 3/4 angle as the top-left reference. Same exact framing, relative head size, ground height, and silhouette alignment in each cell; no camera or head angle change; conserve identity and all texture details. Walking limb motion must actually change in sequence left to right top row then left to right bottom row: near forepaw extended forward, near forepaw contacts the ground, near forepaw planted under chest while far forepaw lifts, far forepaw extended forward while near forepaw is back, far forepaw contacts, near forepaw lifts beneath chest for restart. Make limb positions clearly different with natural same-cycle continuous walk. Slight head bob only. Fit whole leaf tail in every cell. Keep each sprite wholly within its regular grid cell and leave clear gaps. Entire background and ALL holes between tail and body transparent. No floor shadow, no labels, no cell borders or props.

### Expression prompt

Make a new precise 2 columns by 2 rows sprite atlas of the IDENTICAL sitting Moss from attached image. It is an edit identity and composition reference. Don't change body, pose, colors, collar, flower, tail, position, lighting, ear shapes, framing, or viewing angle at all. Duplicate the same full sitting pose aligned in all four cells and change ONLY the tiny areas around eyes and mouth. Top LEFT half blink both eyes half shut, mouth unchanged. Top RIGHT blink both eyes fully shut with dark gently curved lids, mouth unchanged. Bottom LEFT eyes open as original, mouth open a little expectantly for a berry (no berry visible, no teeth). Bottom RIGHT eyes pleasantly half closed, tiny subtly rounded cheeks and small closed mouth chewing (no berry visible). A plush moss dragon with fuzzy detailed textures. Equal 2 by 2 cells with identical padding on all sides in each cell, full body wholly within its cell. Real alpha transparent outside AND in any enclosed gaps between the fern tail and ear, no white matte, no checker pattern, no labels, no shadows.
