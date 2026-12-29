# CopperPlay AutoMapper

Build a map while playing a fixed-scale 2D game. The optional Windows viewer reads a screen rectangle locally. It requires no game profile, model, input control or access to emulator memory. The underlying mapper is part of the .NET 8 library.

## Start the viewer

With the .NET 10 SDK on Windows, run from the repository root

```powershell
dotnet run --project tools/AutoMapper -c Release
```

1. Start gameplay in a window. Choose **Select region** and drag over the scrolling playfield, excluding borders, counters and other fixed overlays. Use sharp pixels and keep the game at a constant size.
2. Keep the viewer beside the game. It waits while its window overlaps the selected region. **Pause** before switching apps, opening menus or moving the game. Anything visible inside the rectangle can become part of the saved map, including other windows.
3. The mint outline follows the camera. Drag to pan, scroll to zoom and use **Fit** to see the entire area. Dark gaps represent unseen pixels. **Track** shows estimated actor locations. Enemies and animated scenery can mislead this estimate.
4. Right-click a seen point to pause and label it. If other patches match the surrounding 11 × 11 pixels, you can label them together. Right-click a marker to remove it. Select **Resume** to continue.
5. The mapper tries to recognize revisits. A disconnected moving scene can start another area. Use **New area** to force a split on the next usable frame. Pause to inspect older areas with the drop-down.
6. **Save** preserves all areas, coverage, markers and tracks in a local `.cmap` file. **Open** restores it. Select the same region dimensions to continue. Changing dimensions starts a fresh atlas. **Export** writes the displayed area as a transparent PNG or a self-contained SVG with labeled pins.

Pass a trusted atlas as the first argument to open it. To export the last active area without opening a window, use

```powershell
dotnet run --project tools/AutoMapper -c Release -- --export my.cmap map.svg
```

## Collection mode

Turn on **Collect** or start the viewer with `--collect`. New maps default to off. A saved atlas remembers the setting. The switch is the API contract. A prompt-aware host can interpret a request such as “collect all gems” by enabling `AutoMapper.Collect` and filtering routes by kind. The standalone viewer does no prompt parsing.

* Blue dots identify possible items. The viewer finds compact, uncommon patches that stay fixed across two aligned views. Decorations may appear here and animated or obscured sprites may be missed.
* Right-click a marker to name matching candidates, ignore a false positive, or record an outcome. Ctrl+right-click adds an item on any observed pixel and offers to add matching patterns. Shift+right-click accesses ordinary pins.
* Gold marks discovered items, green marks collected items, red marks missed items and gray marks unreachable items. Right-click to inspect evidence. Screen capture has no inventory reader, so collection is manual unless a host supplied counter evidence. SVG exports include markers with tooltips. PNG stays clean.
* **Next target** pauses and centers on a nearby named item. It defers misses and skips collected, ignored and unreachable sites. If the list runs out, the white ring suggests an unseen cell for exploration. A suggestion can be behind a wall or outside the level.
* **New run** resets pickup credit and attempts across all areas. Use it after restarting or rewinding. The catalog and labels survive. A saved atlas contains one active run, so save separate files to preserve earlier results. An old atlas cannot recover items that disappeared before tracking was enabled.

### Simulator integration

Set `mapper.Collect = true`. For animated sprites pass a `PickupScan` to `Capture(pixels, pickups: scan)`. Supply viewport-local centers, repeatable shape keys and optional item types. Read the HUD before masking it out of the playfield. A `PickupSignal` contains a positive pickup count for a known type and a contact position and radius in the viewport. Only supply a signal for a reliable change in an item-specific counter.

The book looks for exactly that many recently seen items of the same type missing near the contact point. Counter attribution also requires absence on a subsequent observation with the location visible. A cut, masked position, lost registration or reappearing sprite interrupts verification. A counter can confirm the total even when the locations are ambiguous. Occlusion and animation can still cause misattribution. Generic score changes and disappearance alone never credit items.

Use `mapper.StartRun()` before a new attempt. Restore the matching atlas for a checkpoint. Call `CollectionPlanner.Next(area, from, kind, excluded)` to choose a site or frontier. Use `area.Items.Route(from, kind)` for the item order alone. These use geometric distance. The host supplies feasible input sequences and checks walkability and safety.

`CollectionPlanner.Search` compares bounded input plans from one exact checkpoint. A trial supplies the origin, full trace digest, risk, verified pickup count, confirmed locations and new visible pixels. The planner ranks safe progress by count, target contact, extra visibility and then duration. It reserves one simulation to replay the winner and rejects divergent results. A host should apply the replayed plan only at the matching checkpoint, then replan from its new observations. Completion requires an independent goal or complete inventory and a continuous replay. Never sum pickups across branches.

## Embed in a host

```csharp
var mapper = new CopperPlay.AutoMapper(scope, width, height);
// Repeat for successive overlapping frames, in row-major 0xRRGGBB.
var frame = mapper.Capture(pixels);
if (frame != null)
{
    var area = mapper.Current!;
    var camera = frame.Camera; // top left in area coordinates
    var image = area.Render(); // ARGB, origin at image.Left and image.Top
}
```

Use a stable GameMemoryScope fingerprint for the game, crop and scale. Set fixed overlay pixels to `AutoMapper.Masked`. Pass a verified player position in viewport pixels to `Capture` when available. Only verified positions count as visits in `MapArea.Cells`. Camera visibility and movement estimates are separate. A null result means no accepted placement. The first accepted view defines the origin and later coordinates can be negative.

Persist a nonempty mapper with `Save()` and `AutoMapper.Restore(scope, archive)`. The viewer stores the archive as gzip-compressed JSON. Open only trusted files. Rendering defaults to a 32 million pixel limit per area. The sparse atlas can continue accumulating data in memory.

## Limits

The mapper looks for translations of stable scenery. Provide overlapping frames with less than half a viewport of motion between samples. Highly repetitive rooms, overlays, parallax, rescaling, abrupt jumps and fades can cause incorrect joins or splits. Perspective driving, on-rails shooters and rotating worlds generally lack stable 2D coordinates. Enable mapping only when the game suits it.

Repeated views suppress temporary sprites, but a single observation may retain them. The map shows camera coverage. It cannot infer unobserved terrain, collision rules or what a repeated graphic means.

See the [Superfrog comparison](../../benchmarks/Superfrog/README.md) for a replay and verification example.
