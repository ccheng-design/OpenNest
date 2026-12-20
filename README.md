# OpenNest_IA

[![Support me on Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/petrasvestartas)

**2D polygonal nesting for Rhino / Grasshopper** — pack irregular parts onto sheets with minimal waste
(parts and sheets may have **holes**, parts can nest **inside** holes, and sheets can be **non‑rectangular**).
OpenNest combines native C++ nesting engines with C# packing methods in the Rhino .NET interface.

![Parts nested to fill a shape with OpenNest](docs/assets/screenshot05.png)

## Documentation

Upstream OpenNest documentation and examples — **https://petrasvestartas.github.io/OpenNest/**

## OpenNest_IA in Grasshopper

OpenNest_IA is a separate build based on [OpenNest](https://github.com/petrasvestartas/OpenNest) by Petras Vestartas. Its Grasshopper library ID is `1322e1d4-0485-4289-8754-63864456db40`. The library and all 24 Grasshopper 1 components have new IDs.

Find the **OpenNest_IA** tab in Grasshopper. **Inputs** contains Sheets, Geometry and Merge. **Nesting** contains OpenNest_IA, Classic, Collision, Constructive, 3D and Options. **Packing**, **Geometry** and **Objects** group the remaining tools.

**Existing definitions:** Keep the original OpenNest available to open files created with the original component IDs. To migrate, work on a copy and replace the connected components together using the OpenNest_IA tab, including Sheets and Geometry. The two builds have separate data types. Check quantities, transforms and clearances before replacing an existing production definition.

**Development:** Open `src/opennest_2/opennest_2.sln` and launch the Rhino profile. The project and namespace paths remain stable for existing build scripts. The Windows Grasshopper build writes `OpenNest_IA.gha` under `src/opennest_2/bin/Debug/net7.0-windows/`. Keep the matching `*_ia.dll` engines beside the plugin. The separate Rhino command is `OpenNestIA` when the command plugin is installed. Older downloadable examples and prebuilt packages may still target upstream OpenNest.

## OpenNest_IA packing guide

The **OpenNest_IA** component in Grasshopper 1 now separates three decisions. **Engine** determines how the solver represents free space. **Placement** determines where it puts each part. **Tightening** optionally compacts the layout. The original four placement choices keep their numeric IDs, and eight new choices bring the total to twelve.

[Quick start](#quick-start) · [Engines](#engines) · [Placement](#placement) · [Tightening](#tightening) · [Inputs and automation](#inputs-and-automation) · [90-part example](#90-part-example) · [Build and verification](#build-and-verification)

### Quick start

1. Connect **Sheets** and **Geometry** to OpenNest_IA. Set part clearance in Geometry and sheet clearance in Sheets. The solver uses the offset outlines for nesting and places the original geometry.
2. Expand the component options. Start with **Auto → Gravity → None**. This keeps the previous engine selection behavior and leaves additional tightening off.
3. Leave **Order** empty for automatic sequencing. Set **Batch** to **Off** to combine parts across branches, or keep it **On** to solve each branch separately.
4. Set **Run** to **True**. Changes to inputs or options trigger a new solve. **Esc** stops the current solve and keeps the available result. **Run = False** clears the outputs and preview.
5. Compare layouts using the same part quantities, stock, offsets and rotation settings. Check the number of parts placed before comparing sheet counts.

| Goal | Engine | Placement | Tightening |
| --- | --- | --- | --- |
| Fit irregular parts together | NFP / Minkowski | Gravity | NFP Compaction |
| Pack repeated rectangles (set Rotations to 1 to lock them) | Bounding Box | Strip Packing | None |
| Preserve a large reusable offcut | MaxRects | Minimum Waste | None |
| Combine rectangles and irregular outlines | Auto | Hybrid Strip Packing | None |
| Keep straight cuts feasible | Bounding Box | Guillotine | None |
| Keep parts in horizontal rows | Bounding Box | Shelf | None |
| Compare ways to close gaps on rectangular stock | MaxRects | Bottom Left | Automatic Best Fit |

### Engines

The on-canvas menus filter in sequence. Choose **Engine** first, then **Placement**, then **Tightening**. Changing an upstream option keeps compatible selections. An incompatible placement resets to Gravity or, for Bounding Box, Strip Packing. Incompatible tightening resets to None. The solver checks geometry separately when it runs.

| ID | Engine | Available placements | How it works |
| --- | --- | --- | --- |
| 0 | Auto (default) | All 12 | Uses the original native routing for IDs 0–6, including the rectangular fast path where eligible. IDs 7–10 use the managed rectangular algorithms. ID 11 combines strips and polygon nesting. |
| 1 | NFP / Minkowski | Box, Gravity, Squeeze, Bottom Left, Custom Gravity, Common Edge, Minimum Waste | Uses polygon outlines. A no-fit polygon (NFP) describes relative positions where two parts would overlap. Explicit NFP selection bypasses the rectangular shortcut. |
| 2 | MaxRects | Box, Gravity, Bottom Left, Minimum Waste | Tracks maximal free rectangles, subtracts each placed footprint and removes redundant free regions. |
| 3 | Bounding Box | Strip Packing, Jostle, Guillotine, Shelf | Reserves the rectangular footprint of each part and uses the selected method to organize those footprints. |

Use **NFP / Minkowski** for non-rectangular sheets, sheet cutouts or nesting inside part holes. Set **Element Holes** to **Fill** to allow nesting inside holes. The explicit MaxRects and Bounding Box engines require identical, rectangular sheets without holes. They reserve the entire part envelope, so recesses and internal holes do not provide usable space. Strip Packing additionally requires hole-free parts that fill at least 95% of their bounding box in a tested orientation. Rounded clearance corners are supported.

### Placement

| ID | Method | Placement rule |
| --- | --- | --- |
| 0 | Box | Minimize the area of the bounding rectangle around the placed parts. |
| 1 | Gravity (default) | Favor a compact layout with a stronger penalty for increasing width than height. |
| 2 | Squeeze | Minimize the convex hull area of the placed geometry. |
| 3 | Bottom Left | Prefer the lowest feasible position, then the leftmost. |
| 4 | Custom Gravity | Bring each part's bounding-box center close to the **Gravity Point** target. |
| 5 | Common Edge | Favor shared contact between offset part outlines. Sheet edges are excluded. This does not merge toolpaths. |
| 6 | Minimum Waste | Favor a large, full-length strip of unused stock. On irregular stock the bounding rectangle gives an estimate. |
| 7 | Strip Packing | Build horizontal or vertical strips, then use bounded backtracking to distribute the strips across sheets. Compare permitted orientations, including mixed quarter turns. |
| 8 | Jostle | Place parts in free rectangles and shift existing parts in several directions to make room when a part fails to fit. |
| 9 | Guillotine | Split each free rectangle with straight cuts. Try different split directions and part sequences while preserving earlier cuts. |
| 10 | Shelf | Fill horizontal rows, reusing space in an existing row before opening a new one. |
| 11 | Hybrid Strip Packing | Try interlocking repeated profiles and rectangular strips. Use NFP to place irregular parts in the remaining space or solve the whole job. |

**Strip Packing and Shelf** differ in how they allocate space. Strip Packing compares row and column layouts across sheets. Shelf fills rows as it goes and can turn individual parts. Strip Packing has search limits of 1,024 parts, 256 strips and a 30,000-step assignment budget per direction. A failed search does not prove that a job is impossible.

**Rotations** sets the allowed angles for all engines. A positive Geometry **Rotations** value overrides the solver for that part. Leave it empty or set it to 0 to inherit the solver setting.

| Count | Allowed orientations |
| --- | --- |
| 1 | Original orientation only |
| 2 | 0° and 180° |
| 4 (default) | 0°, 90°, 180° and 270° |
| 8 | Every 45° |

**All Rotations** expands the search. Off still permits rotation. A part can stay at 0° when turning it offers no benefit. Tightening preserves the placement orientation. For grain-sensitive work set Rotations to 1 or 2 as appropriate and check any per-part overrides.

MaxRects and strip methods compare rotated outlines using their bounding boxes. Opposite angles have identical box dimensions, so a half turn alone usually leaves the layout unchanged. These methods sample up to eight distinct envelope orientations per group and compare selected combinations. Native NFP evaluates up to eight angles per placement with All Rotations on. If a count above eight excludes 45° steps, the native solver uses its first-fit grid search for that job to avoid forbidden angles. Large grids and mixed orientations can take longer. The search does not exhaust every combination.

### Hybrid Strip Packing

Choose **Auto → Hybrid Strip Packing → None**, or supply `nesting_engine 0` and `placement_type 11` as separate Options items. Leave **Order** empty and use **Batch Off** to let rectangles and irregular parts share stock across branches.

- **Rectangles** compare the original strip layout with permitted rotations. A complete rectangular fit skips the native NFP search. At Rotations 1 the 90-part test still fits five sheets. Sheet IDs can change when fuller sheets move to the front. With rotation enabled a more compact layout can win a sheet-count tie.
- **Repeated profiles with tabs or recesses** can use **staggered strips** on identical rectangular sheets without cutouts. Hybrid checks the outer contours in both directions to find a safe alternating shift and row spacing. It tries different stack lengths and can share a shift across adjacent stacks. Each staggered pass uses one permitted orientation per group. A staggered layout wins a sheet-count tie against rectangular envelopes. The search uses conservative contour bounds and may miss some interlocks.
- **Mixed staggered strips** tries placing two different profile heights in one column when widths and tab positions are compatible. Hybrid checks a shared contour for the lateral shift and safe overlap, then compares combinations of neighboring columns. This pass preserves the allowed placement angles and runs with automatic group order. Because the search is bounded, it may miss other combinations.
- **Staggered strips + refill** tries to avoid a lightly loaded last sheet. Hybrid takes incomplete stacks apart and places individual pieces in unused bands above complete stacks. It also tries separating adjacent columns to free up space, then redistributes the resulting blocks across sheets. It keeps the configured clearances and orientations. Leave **Order** empty to enable this pass.
- **Fill earlier sheets first** runs automatically on identical rectangular sheets without cutouts when **Order** is empty. Hybrid minimizes sheet count first. On ties it favors more material on the fullest sheet, then the next fullest, using original net part areas where available. It checks openings on each sheet for parts from later sheets, starting with the least loaded sheet as the source. It preserves each part’s angle, sheet margins and part clearance. The search uses conservative bounds around the outlines and can miss tight fits. It does not guarantee 100% utilization or a single contiguous offcut. Use **Batch Off** to allow moves between branches.
- **Shared rows**. When the tops of neighboring stacks line up, Hybrid tries placing their exposed upper parts together across the available width. It tests small lateral shifts to let tabs interlock, then checks whether later sheets can contribute more parts. Existing interlocked rows and rows supporting other parts stay in place.
- **Final sheet**. After moving parts forward, Hybrid tries rebuilding the remaining sheet in several part orders. It tests small sideways shifts to interlock tabs and prefers a larger uninterrupted strip of unused stock along the top or right edge. It keeps the existing placement if the alternatives fail or offer no improvement. Sheet assignments and part angles stay fixed during this step.
- **Mixed outlines** on identical rectangular sheets can use a conservative strip layout built from all part envelopes. When there is room to improve, the solver reserves the rectangular strips as blocked regions and uses NFP Gravity for the remaining parts. A full NFP pass can release the strips when they prevent a complete fit or another sheet might be saved.
- **Irregular stock, sheet cutouts and different sheet sizes** go directly to full NFP. Explicit group order disables the mixed pass that would put rectangles ahead of other groups. Native passes use the configured rotation settings. Use one rotation for grain-sensitive work.
- The solver keeps a complete candidate with the fewest sheets among the layouts it tries. It publishes the combined result after the search and reports an error if no complete layout fits. The component label identifies the winning strategy. Mixed jobs can take longer than rectangular jobs. For irregular sheets or sheet cutouts, leave Tightening at None.

See [HybridStripPacking.cs](src/opennest_2/nest_lib/Rhino_Implementation/HybridStripPacking.cs) for layout selection and [HybridSheetFill.cs](src/opennest_2/nest_lib/Rhino_Implementation/HybridSheetFill.cs) for the final sheet fill pass.

### Tightening

**None is the default.** The selected placement method keeps its own result. Strip Packing never automatically replaces another placement method.

| ID | Method | Behavior |
| --- | --- | --- |
| 0 | None | Keep the placement result without an extra compaction pass. |
| 1 | Jostle | Try shifts from opposing corners, then settle parts toward the bottom left. |
| 2 | Directional Compaction | Sweep down, left and down again, stopping at neighboring parts and sheet boundaries. |
| 3 | NFP Compaction | Request three native polygon-based compaction passes during the solve. Available with Auto or NFP and Box, Gravity or Squeeze. |
| 4 | Automatic Best Fit | Compare directional and jostle passes with the original layout on each sheet. Keep an improvement only if it reduces the occupied extent measured from the sheet origin. |

Jostle **placement** can make space for another part during nesting. Jostle **tightening** works after placement. The three post-placement options (1, 2 and 4) preserve sheet assignments, part identities and angles. They can consolidate unused space within a sheet but cannot reduce sheet count. They require rectangular sheets without holes and move overlapping part envelopes together to preserve interlocking geometry.

Keep tightening at **None** when straight-cut feasibility, shelf rows, common-edge contact or the original gravity target matters. Moving parts afterward can change those properties. Guillotine generates a layout, not a machine cutting program.

### Inputs and automation

- **Order** accepts a list of zero-based geometry group indices. For three groups, `2, 0, 1` places the third group first. Include each group exactly once. Copies stay together. Each batch follows the applicable portion of the requested order.
- **Gravity Point** applies to Custom Gravity. Supply a world XY point on the first sheet. Its offset from the lower-left corner of the sheet bounds repeats on subsequent sheets. Leave it empty to target each sheet's center.
- **Batch** defaults to On. Each Geometry branch is solved separately and can use multiple sheets. A flat list forms one batch. Turn Batch off to optimize the whole job together.
- **Iterations**, **Seed**, **Mutation** and **Population** control the native genetic search. The managed rectangular methods use their own bounded placement passes.

The optional **Order** and **Gravity Point** inputs follow **Run**. Existing input indices and the `placement_type` key are preserved. The **OpenNest_IA Options** component appends Engine and Tightening after its existing inputs. Unset engine and tightening inputs leave the corresponding on-canvas selections in control.

To drive the **Options** input from a Grasshopper panel, supply one line per list item. This example selects MaxRects, Minimum Waste, directional compaction and four orientations.

```text
nesting_engine 2
placement_type 6
tightening 2
num_of_rotations 4
```

The tables above list the numeric IDs. Choice labels such as `placement_type Minimum Waste` also work. Wired values override the corresponding on-canvas settings. Explicitly incompatible wired combinations produce a validation error. If a dropdown appears to revert, check the incoming Options list.

### Solve time and sheet utilization

The black status label below OpenNest_IA shows elapsed time while solving and retains the final duration. It covers the background solve across all batches, excluding queue time and the final Grasshopper output and preview assembly.

Connect **Utilization %** to a Panel for a numeric list in zero-based **Sheet Id** order. A value of `75` means 75%. The solver divides the total area of placed parts by the usable area of each output sheet and multiplies by 100. It uses the original part curves, subtracts part holes and sheet cutouts, and excludes part clearance, annotations and unplaced copies. The sheet boundary reflects any upstream sheet inset. A skipped sheet before the last used sheet reports 0%. Unused trailing stock is omitted. If an area cannot be measured, the component reports a warning and returns `NaN` for the affected sheet.

### 90-part example

Use six available **20 × 12 in** sheets and 30 copies each of **6 × 2 in**, **4 × 3 in** and **3 × 2 in** rectangles. Apply a **0.125 in** outward offset to each part with no additional sheet inset. This targets **0.25 in** between original parts and **0.125 in** at the sheet edge. Use one combined batch, automatic order and no extra tightening.

| Layout | Sheets used | Part area | Utilization | Unused area |
| --- | ---: | ---: | ---: | ---: |
| Original Rhino example | 6 | 900 in² | 62.5% | 540 in² |
| Strip Packing, fixed orientation | 5 | 900 in² | 75.0% | 300 in² |

This job used one fewer sheet and reduced unused area by 44.4%. Utilization divides the original part area by the full area of the sheets used. It excludes clearance offsets from the part area. Results depend on the geometry and settings.

| Placement tested with rounded offsets | Fixed orientation | Quarter-turns allowed |
| --- | ---: | ---: |
| MaxRects / Box | 5 | 5 |
| MaxRects / Gravity | 5 | 5 |
| MaxRects / Bottom Left | 6 | 5 |
| MaxRects / Minimum Waste | 5 | 5 |
| Bounding Box / Jostle | 5 | 5 |
| Bounding Box / Guillotine | 5 | 5 |
| Bounding Box / Shelf | 6 | 5 |

### Build and verification

See the [developer guide](docs/developing.md) for the native and Grasshopper builds. Rebuild the native library and deploy it alongside the matching Grasshopper component when changing the native API. Custom placement and ordered nesting depend on the updated native entry points. Close any Rhino session using the plugin before replacing the loaded files.

- [Native placement](src/opennest_cpp/src/NfpWorker.cpp) uses [NFP edge alignment](src/opennest_cpp/src/NfpAlignment.h) to consider positions along feasible edges where a moving part aligns with the current layout bounds. The additional candidates apply to eligible Box and Gravity scoring paths. The [C++ alignment check](src/opennest_cpp/bench/alignment_test.cpp) uses compile-time assertions.
- [Strip Packing](src/opennest_2/nest_lib/Rhino_Implementation/StripPacking.cs) and [rectangular packing and tightening](src/opennest_2/nest_lib/Rhino_Implementation/RectangularPacking.cs) implement the managed strategies. The [solver adapter](src/opennest_2/nest_lib/Rhino_Implementation/rhino_example_cpp.cs) maps their outputs back to the original part groups and sheets.
- The [option catalog](src/opennest_2/grasshopper/nest_options_catalog.cs) defines the menu labels, numeric IDs and cascading selections. The [Grasshopper component](src/opennest_2/grasshopper/component_nest2.cs) applies the settings to combined and batched solves.

Run the [regression harness](tools/strip_check/Program.cs) from the repository root with the .NET 11 SDK. The test project copies the Windows native library from `src/opennest_cpp/build/Release/nfp_nest.dll`. Build that library first.

```sh
dotnet run --project tools/strip_check/strip_check.csproj
```

The harness covers the 90-part example, 280 randomized rectangular layouts, 21 tightened layouts, 240 menu combinations and wired conflicts. On Windows it also checks mixed strip filling, interlocking triangles, L-shaped stock, sheet cutouts and native NFP compaction for Box, Gravity and Squeeze. These checks cover solver and menu logic. Verify the rendered dropdowns, saved definitions and live previews in Grasshopper separately.

## Python

For **Python**, the COMPAS plugin **compas_nest** provides access to the native nesting engines
(`pip install compas_nest`; runs in the Rhino 8 Script Editor too):
**https://petrasvestartas.github.io/compas_nest/**

## License

OpenNest is released under the **MIT License** — see [LICENSE](LICENSE).

## Credits

Developed by Petras Vestartas.

Builds on published nesting methods — see **[CREDITS.md](CREDITS.md)**. 
