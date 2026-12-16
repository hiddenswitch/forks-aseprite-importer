# Aseprite Importer for Unity with named slices

Hidden Switch fork of [Unity 2D Aseprite Importer 6.0.0](https://github.com/needle-mirror/com.unity.2d.aseprite/tree/6.0.0), for Unity 6000.6. Keep the existing package name and importer GUIDs. Replace the registry entry in Packages/manifest.json with the Git dependency below. Pin a release or commit for reproducible builds.

```json
"com.unity.2d.aseprite": "https://github.com/hiddenswitch/forks-aseprite-importer.git#v6.0.0-hiddenswitch.2"
```

## Use a slice

1. Draw a named [Aseprite slice](https://www.aseprite.org/docs/slices/). Optionally set a nine-patch center and pivot. Save the layered .ase or .aseprite file.
2. By default each slice crops the visible composition. To isolate moving artwork, put its layers in a top-level group named `Slice - Name` for a slice named `Name`. The group name is a Unity selection convention. Both editors store it as an ordinary group. Hidden groups follow the importer's Include Hidden Layers setting.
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
3. Use **26 pixels of height** and put the baseline **20 pixels below the top**. Rows 20 through 25 are available for descenders. The entire cell width is the advance including side bearings and tracking. The importer trims transparent margins from each glyph while preserving the ink's placement.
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
