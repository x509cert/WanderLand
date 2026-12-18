# Wanderland

Wanderland is a native C# desktop exploration game. It uses .NET 10, Raylib-cs and OpenGL 3.3. The Windows build targets x64 and also runs under Windows on ARM with x64 emulation and a compatible graphics driver.

## Play

Run `bin\Wanderland-win-x64\Wanderland.exe` from the published folder. Keep the DLLs, `Assets` and `Shaders` with the executable. No browser or network connection is needed.

From source, use a .NET 10 or newer SDK:

```powershell
.\build.ps1 -Run
.\build.ps1 -Run --seed 12345
```

| Control | Action |
| --- | --- |
| WASD or arrows, Shift, Space | Walk, run, jump |
| Drag, mouse wheel | Look, zoom |
| Q, F, X | Auto-walk, flashlight, sit |
| M | Map, waypoints, distance units and scavenger hunts |
| C, Y, K | Hiker and pets, seasons and weather, trail kit and sound |
| Z | Stargaze after dark, or return to the trail |
| T, G, E | Pitch or pack a tent, build or extinguish a fire, enter a shelter to rest |
| V | Launch a canoe facing open water or get out |
| B, P | Binoculars, save a full-resolution PNG without the HUD |
| N, F11, Esc | New world, borderless fullscreen, back or quit |

**Xbox controller:** Move with the left stick, look with the right, and zoom with LT/RT. Hold RB to run and click the left stick for auto-walk. A jumps, B sits or goes back, X enters a shelter, Y takes a photo, and LB toggles binoculars. D-pad up toggles the flashlight, left handles the tent, right handles the fire, and down launches or leaves the canoe. View opens the map and Menu opens the trail kit. Use the D-pad or left stick and A to navigate menus. On the map, use the right stick and X to place a waypoint.

Walk into deep water to **swim breaststroke**. Keep moving to pull, breathe, kick and glide. Release the controls to tread water. The flashlight is stowed while swimming and returns when you reach land. For a wildlife outing, select **Map > Herd** and follow the hoofprints to find adult goats with kids and babies. Stay 4-10 metres away to observe them.

Choose a companion in **Hiker**. Dogs wade into the shallows and paddle alongside you in deep water. Cats wait on dry ground and rejoin you on land.

Press **G** or **D-pad right** to light the nearest campsite fire ring within 4.5 metres, even if you're facing away. If there's no ring nearby, face clear, level ground to build a new fire. Press again to pour water on the fire. Campsite rings remain available to relight.

Press **T** on clear, level ground to pitch the tent, or press it again to pack up. You can drag to look around while the hiker works. Movement resumes when the action finishes.

The flashlight follows the hiker's hand and points in the direction the hiker faces. Dragging to orbit the camera does not redirect it. To aim, turn the hiker by walking. At night, open **Y** and select **Face the moon** to look toward the moon without turning the hiker. Moonlight casts shadows and reflects on water; cloud cover dims it.

For **stargazing**, choose **Seasons & sky > Night**, then **Stargaze**, or open the trail kit after dark. Choose a chart by clicking its name or pressing Xbox X. Page Up/Page Down or LB/RB cycle through the charts. Drag, use the arrow keys, or move the right stick to bring each gold ring into the central finder. Trace every star to log the constellation. Click a star, press Tab, or use D-pad left/right for details. R or Xbox A recentres the chart. Storms obscure the stars and dawn ends the outing.

Photos go to the launch directory. The field journal, master volume, distance units and hiker preferences are saved on exit in `%LOCALAPPDATA%\Wanderland\fieldbook.json`. Use the displayed world seed to revisit a landscape. The seed reproduces the terrain and starting view, not the exact placement of every tree or shelter in the browser edition.

`Wanderland.html` remains the original browser edition. The desktop version simplifies some missions and shelter interactions and does not include the browser's touch controls, cabin decoration, hammock, tea or postcard gallery.

## Build and check

Run `.\build.ps1` to publish without launching, or add `-Run` to play the same build. Both use a self-contained Windows x64 Release build with compiler optimizations, ReadyToRun precompilation, tiered compilation and dynamic profile-guided optimization. Game arguments after `-Run` go directly to the published executable.

```powershell
dotnet test .\Tests\Wanderland.Tests.csproj -c Release
.\build.ps1
.\build.ps1 -Run --smoke --seed 12345
```

The smoke run requires a graphical session. It renders the landscape, distant peaks at normal and binocular zoom, portraits, moonlight, flashlight, walking, running, campsite actions, wildlife, pets, the star guide, settings and swimming with a dog into a new temporary folder, prints the path and exits without changing the field journal.

## Art and audio

The checked-in assets are baked from the supplied game. The 4096 x 4096 environment atlas and 1024 x 1024 face textures use mipmaps. `Models.zip` contains indexed meshes grouped by joint in the bind pose. C# animates the characters and streams terrain tiles; GPU shaders draw instanced vegetation, water reflections, shadows and changing light.

`Assets\Stars.json` contains 18 tangent-plane charts adapted from the browser edition using David Nash / Astronexus [HYG 4.1](https://www.astronexus.com/hyg). The adapted catalog is distributed under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).

Rebuilding assets is optional. With PowerShell 7, Edge and a local copy of the `three.min.js` version linked in the original HTML (0.149.0), run `.\tools\Bake.ps1 -Three C:\path\to\three.min.js`. The converter uses source ranges in the original HTML; update those ranges if its layout changes. Neither JavaScript nor Edge is used by the desktop game.

Field recordings from the original game: National Park Service (Yosemite spotted owl, Muir Woods stream, Rocky Mountain hairy woodpecker by J. Job, Everglades American green tree frog by Theresa Thom). Footsteps and splashes: TinyWorlds, Fantozzi, qubodup and ezwa on OpenGameArt. Public domain / CC0.
