# Aseprite Importer for Unity with named slices

Hidden Switch fork of [Unity 2D Aseprite Importer 6.0.0](https://github.com/needle-mirror/com.unity.2d.aseprite/tree/6.0.0), for Unity 6000.6. Keep the existing package name and importer GUIDs. Replace the registry entry in Packages/manifest.json with the Git dependency below. Pin a release or commit for reproducible builds.

```json
"com.unity.2d.aseprite": "https://github.com/hiddenswitch/forks-aseprite-importer.git#hiddenswitch/slices"
```

## Import multiple world prefabs

Enable **Layer hierarchy → World** and **Composite Children**. Choose each assembly folder with **Toggle hierarchy root…**. Apply, then expand the asset. Drag each named prefab into a scene, or assign the prefab reference to a GameObject field. Each prefab uses the canvas top left as its origin. Moving a child in Aseprite changes its imported local position. Keep the source .meta file.

- Each immediate child becomes one SpriteRenderer. A child folder combines its visible paint layers in stack order. Hide the child itself to keep a switchable pose in the prefab, initially inactive. Frame zero supplies the pose. Use separate animated files for clips.
- A native slice named like the child, or a folder named `Slice - Name` for a slice named `Name`, supplies the bounds, pivot and optional nine-patch. The renderer references the same named sprite subasset. Without a slice, the importer clips the combined cel bounds to the canvas and centers the pivot.
- Use unique root names and unique child names per folder. Use normal blending and opaque folders. No user-data marker is required. Plain World mode still emits the editable per-layer hierarchy. Canvas and Toolkit keep their original layout behavior.

## Use a slice

1. Draw a named [Aseprite slice](https://www.aseprite.org/docs/slices/). Optionally set a nine-patch center and pivot. Save the layered .ase or .aseprite file.
2. By default each slice crops the visible composition. To isolate moving artwork, put its layers in a group at any depth named `Slice - Name` for a slice named `Name`. The group name is a Unity selection convention. Both editors store it as an ordinary group. Hidden groups follow the importer's Include Hidden Layers setting.
3. In Unity, expand the asset and choose the named Sprite subasset. The standard sprites, animation clips and main asset remain available. For UI set Image Type to Sliced, enable Fill Center, and resize the RectTransform. Keep the RectTransform pivot aligned with the sprite pivot for anchored growth.

The [0x2022 format](https://github.com/aseprite/aseprite/blob/main/docs/ase-file-specs.md#slice-chunk-0x2022) uses integer coordinates relative to the upper-left of the slice for both the center and pivot. The canvas origin is used only for cropping. For bounds W × H, a center (x, y, w, h) becomes Unity borders (x, H-y-h, W-x-w, y) in left, bottom, right, top order. Pivot (px, py) becomes (px/W, 1-py/H). Missing pivots default to the center and missing borders to zero. Transparent margins are retained. Invalid centers warn and use zero borders.

Animated documents produce Name [0], Name [1], etc. A key stays active until replaced. Empty keys hide the slice. Repeated names receive numeric suffixes. Subasset identifiers depend on name and frame, so moving a boundary preserves references. Original clips still animate the original sprites. Each active slice frame uses a separate full-rect RGBA32 texture with the importer’s PPU, filter, read/write and color space settings. Account for this memory when slicing long animations. TileSet import is unchanged. Raster composition uses the upstream layer and linked-cel merger.

## Verification

Add com.unity.2d.aseprite to testables in the host manifest, then run the EditMode filter UnityEditor.U2D.Aseprite.Tests.SliceTests. The small synthetic fixtures under Tests~/Fixtures cover an Aseprite document, its Besprited browser save, and a four-frame keyed slice round-tripped through both. Checks include asymmetric borders, offset and clipped bounds, transparent group isolation, UTF-8 names, key changes, hidden frames, pivot conversion and stable references.

To update, merge the next compatible Unity release from the needle-mirror upstream and rerun the fixtures in the corresponding Editor. Remove obsolete package signatures and private related test package references when preparing a modified UPM package. The fork retains the Unity Companion License in LICENSE.md.

## Pixel fonts for TextMesh Pro and UI Toolkit

The importer recognizes `*.font.aseprite` and `*.font.ase`. This opt-in mode imports the Unicode slices as two static fonts sharing a point-filtered, non-mipmapped atlas. The ordinary importer's main asset remains available. Regular Aseprite files keep their named sprite behavior. The package depends on Unity UI 2.6.0 for TextMesh Pro.

1. Draw a single frame on transparency. The importer takes the visible alpha as white ink so text color can tint it.
2. Place one named slice per Unicode scalar, such as `U+0041` for A, `U+0067` for g, and `U+1F34B` for 🍋. Use four to six hexadecimal digits. Add a blank `U+0020` cell for space. Every cell must fit inside the atlas.
3. Use the same height for every Unicode slice. Set the baseline with the Y coordinate of each slice pivot. Without pivots the baseline is the cell bottom, except for existing 26-pixel faces where it stays at row 20. The entire cell width is the advance including side bearings and tracking. The importer trims transparent margins from each glyph while preserving the ink's placement.
4. Save under Assets and expand the file in the Project window. For `Riviera.font.aseprite`, the subassets are `Riviera TMP` and `Riviera UI Toolkit`. Reimporting updates these in place.

### TextMesh Pro

Import TMP Essential Resources from Window → TextMeshPro before importing the font. Assign the **TMP** subasset to a TextMeshProUGUI font field. Use size 26, normal weight, no auto-sizing and zero character spacing at native scale. If the mobile bitmap shader is unavailable, the material uses UI/Default. Reimport the font after adding TMP Essential Resources to switch shaders.

### UI Toolkit

Use the **UI Toolkit** subasset for the label's Font Definition. Set Text Generator to **Standard**. Unity 6000.6 deprecates static font assets for Advanced Text Generator, which needs a vector font source. This hand-drawn atlas targets the Standard backend.

```csharp
// In a component with a serialized reference to the UI Toolkit subasset.
[SerializeField] UnityEngine.TextCore.Text.FontAsset font;

void Apply(UnityEngine.UIElements.Label label)
{
    label.style.unityTextGenerator = UnityEngine.TextGeneratorType.Standard;
    label.style.unityFontDefinition = UnityEngine.UIElements.FontDefinition.FromSDFFont(font);
    label.style.fontSize = 26;
}
```

Use integer multiples of the native size and align the final panel or canvas scale to whole screen pixels for crisp edges. This static atlas has no font file to synthesize missing characters. Author missing glyphs in the source or configure a fallback in the consuming project.

Run the EditMode filter `UnityEditor.U2D.Aseprite.Tests.BitmapFontTests` to check import and reimport, glyph bearings, space advance, transparency, supplementary characters, atlas sharing, and UI Toolkit font assignment.

### Colored bitmap faces

Without metadata the importer keeps white ink and the original alpha for tinting. To preserve palette colors, put one marker in one layer's User Data text. The header and JSON are separated by a literal newline. For `RivieraLCD.font.aseprite` use

```text
besprited:font:v1
{"family":"RivieraLCD","style":"Regular","color":true}
```

For `RivieraLCDItalic.font.aseprite` use the same family and set `"style":"Italic"`. Each source keeps its own TMP font, UI Toolkit font, material and RGBA atlas. The file stem identifies the subassets in the Project view. Keep each source .meta file for stable bindings. A malformed or duplicate marker fails font generation.

Use normal styling and a white tint. The italic face already contains slanted pixels. Switch the actual font references and assign the matching TMP material. This example takes the two subassets from the desired face.

```csharp
using UnityEngine;
using UnityEngine.UIElements;
using TMPro;

static void ApplyFace(TMP_Text text, Label label, TMP_FontAsset tmp,
                      UnityEngine.TextCore.Text.FontAsset core)
{
    text.font = tmp;
    text.fontSharedMaterial = tmp.material;
    text.fontStyle = FontStyles.Normal;
    text.color = Color.white;
    label.style.unityTextGenerator = TextGeneratorType.Standard;
    label.style.unityFontStyleAndWeight = FontStyle.Normal;
    label.style.unityFontDefinition = FontDefinition.FromSDFFont(core);
    label.style.color = Color.white;
}
```

Color faces use UI/Default and the hinted color render mode. Keep one transparent pixel between glyphs, including across opposite edges of the repeating atlas. This protects against adjacent texels when Unity expands the glyph quad. The blank space can be outside the Unicode slice, keeping the original advance. Preserve the 26-pixel cell and 20-pixel baseline. For a 1× check, render the same string at integer coordinates, switch faces and switch back. Compare the full output to the source glyph cells, including edge characters and translucent pixels.

## Opt-in hierarchy layouts

Use Unity 6000.6 with TMP Essential Resources installed. Select a regular .aseprite or .ase file in the Project view. Open **Layer hierarchy** and choose World, Canvas, Toolkit or any combination. **Toggle hierarchy root…** selects a layer or group and includes its descendants. The menu prefers stable IDs. Roots also accept exact case-sensitive paths such as `Menu/Ticket` or `#ticket`. An empty list selects nothing. Add any licensed project fonts and click Apply.

Expand the source file in the Project view. The importer creates subassets inside that asset. Drag **World Layout** into a scene or **Canvas Layout** under an existing Canvas. These are imported prefab roots. Store edits as scene overrides or in a wrapper prefab. The normal main asset and named slices remain available. Avoid displaying the original composition beneath a second copy of the same artwork.

- World uses SpriteRenderer and TextMeshPro. The canvas center is the origin. One source pixel spans 1 / pixels-per-unit world units. Sorting order follows the layer stack.
- Canvas uses Image and TextMeshProUGUI. Use a pixel-perfect Canvas with one UI unit per pixel and matching reference pixels per unit. Sibling order follows the source stack.
- **UI Toolkit** is a reusable runtime template with absolute positioning, transform origins, sprite backgrounds and editable Standard TextCore labels. Reference `Unity.2D.Aseprite.Layout` from your assembly and assign the template subasset to the field below. It instantiates a fresh tree on each call. It does not write a UXML file or produce a VisualTreeAsset.

```csharp
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.U2D.Aseprite;

public class ShowTicket : MonoBehaviour
{
    public AsepriteTemplate template;
    public UIDocument panel;

    void OnEnable()
    {
        var tree = template.Instantiate();
        panel.rootVisualElement.Add(tree);
        var label = tree.Q<Label>("ticket-label");
        if (label != null) label.text = "Mushroom\nPizza";
    }
}
```

The layout represents frame zero. A selected hidden layer stays present and inactive. The top selected node inherits ancestor visibility. Child visibility is local. Pixel layers use normal alpha compositing with source layer and cel opacity baked into textures. Use opaque groups and normal blending. Group opacity, adjustment effects, masks, non-normal blending, cel z-index, animation and tilemaps are outside the layout model. A plain group without a slice is a zero-sized pivot container with visible overflow. Author unique slice group names. Named sprite composition includes descendants at any depth. A hierarchy sprite uses the bounds, pivot and nine-patch center of its **direct** `Slice - Name` parent. Resize the leaf SpriteRenderer.size, Image RectTransform or background element to stretch it. Explicit node pivots take precedence.

### Identity and text metadata

Put UTF-8 metadata in layer user data text. Use one literal newline between the header and JSON. Pivots and rects use absolute top-left canvas pixels. A rect contains x, y, width and height. The slice format still uses relative coordinates. Example group metadata follows.

```text
besprited:node:v1
{"id":"ticket","pivot":[724,147]}
```

Give a text layer its own raster ink, separate from the background. A recognized label replaces only that ink inside the layouts. Normal named sprites retain the original pixels.

```text
besprited:text:v1
{"id":"ticket-label","text":"Pepperoni\nPizza","font":"PixelOperator8","fontSha256":"5cccb9ef6cf18977b6e5721d49a1a6e78dd6a6f1c4f69537470f7dc1dc829ffc","license":"CC0-1.0","rect":[695,162,58,18],"pivot":[695,162],"size":8,"lineHeight":11,"color":"#352F44","margins":[0,0,0,0],"align":"left","verticalAlign":"top","antialias":false}
```

Use unique, immutable IDs without slash characters on each selected node and ancestor. Unity object names use those IDs so label edits, layer renames and sibling reordering keep the same binding paths. The template retains source display names too. IDs fall back to the layer UUID, then a hash of the path. Keep the .meta file. Changing IDs, losing UUIDs, renaming path-based nodes, reparenting, changing output or component type, or switching to raster fallback can invalidate references. Font identifiers include the file hash, pixel size and line advance. Duplicate IDs are an import error.

**Licensed Fonts** is an explicit allowlist of Font assets under Assets. Import only files you can redistribute and retain their license. Neither family name nor license metadata grants permission. The importer compares the exact file SHA-256 and never looks up or copies installed OS fonts. Missing metadata keeps pixels. Unmatched fonts, missing TMP bitmap shaders, unsupported glyphs, malformed layouts or requested antialiasing fall back to the source raster. Label alpha multiplies the metadata alpha by the source layer and cel opacity.

The rasterizer bakes a single 1024 × 1024 point-filtered bitmap atlas per backend, font digest, size and line advance. Size is 1 to 128 pixels per em. It requests printable ASCII, Extra Characters and source text for the font. Stay within the available glyphs and atlas capacity. Use explicit newlines, positive line height, margins in left/top/right/bottom order, left/center/right and top/middle/bottom alignment. The top anchor uses the capital height. Left alignment compensates the first glyph bearing. Centered Toolkit text includes a one-pixel rounding adjustment calibrated on PixelOperator8. Check other fonts and fractional scales in your target renderer. Labels use plain text with overflow and no wrapping. Scale at integer multiples for crisp pixels or reimport at another size. These fonts are static bitmaps. To save a separate snapshot select the generated TMP or TextCore font and use **Assets → Export Aseprite Bitmap Font**. Its own material and atlas are embedded in the .asset. Keep the font license with the export.

### Regression checks

Enable the package in manifest testables and run the EditMode filter `UnityEditor.U2D.Aseprite.Tests`. Synthetic fixtures cover hidden raster fallback, selection, nested slice clipping, alpha isolation, Y orientation, nine-slice settings, component references, source rename and reordering. For a project acceptance test at 1×, render only the text over white in each backend and compare the complete ink mask and RGB to the source cel. Save instances of both layouts in a scene and a wrapper prefab with label overrides. Store direct references to their nested transforms, components, sprites and fonts. Edit the source pixels, layer names, order and label text without changing IDs. Force reimport and reopen Unity. Check the direct references, local file IDs, updated defaults and retained overrides.
