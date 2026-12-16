using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using Core = UnityEngine.TextCore.Text;

namespace UnityEditor.U2D.Aseprite
{
    public partial class AsepriteImporter
    {
        const int FontHeight = 26;
        const int FontBaseline = 20;

        void ImportBitmapFont(AssetImportContext ctx, List<Layer> layers, List<SliceChunk> slices)
        {
            var glyphs = new SortedDictionary<uint, RectInt>();
            foreach (var slice in slices)
            {
                if (!slice.name.StartsWith("U+", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (slice.name.Length < 6 || slice.name.Length > 8 ||
                    !uint.TryParse(slice.name.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) ||
                    code > 0x10FFFF || code >= 0xD800 && code <= 0xDFFF ||
                    slice.keys.Count != 1 || slice.keys[0].frame != 0)
                {
                    ctx.LogImportError($"Invalid Unicode slice '{slice.name}'. Use one frame-zero key per scalar.");
                    return;
                }

                var r = slice.keys[0].bounds;
                if (r.width <= 0 || r.height != FontHeight || r.x < 0 || r.y < 0 ||
                    r.width > m_CanvasSize.x - r.x || r.height > m_CanvasSize.y - r.y ||
                    !glyphs.TryAdd(code, r))
                {
                    ctx.LogImportError($"Duplicate or invalid slice '{slice.name}'. Use unique, in-bounds {FontHeight}px-high cells.");
                    return;
                }
            }

            var frames = CellTasks.GetAllCellsPerFrame(layers);
            if (m_AsepriteFile.noOfFrames != 1 || !frames.ContainsKey(0) || glyphs.Count == 0 || !glyphs.ContainsKey(32))
            {
                ctx.LogImportError("A bitmap font requires one visible frame and Unicode slices including U+0020.");
                return;
            }

            var family = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(ctx.assetPath));
            var merged = CellTasks.MergeCells(frames, family)[0];
            var atlas = new Texture2D(m_CanvasSize.x, m_CanvasSize.y, TextureFormat.RGBA32, false)
            {
                name = family + " Atlas", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            try
            {
                var source = merged.cellRect;
                var pixels = atlas.GetRawTextureData<Color32>();
                for (var y = 0; y < atlas.height; ++y)
                    for (var x = 0; x < atlas.width; ++x)
                    {
                        var alpha = source.Contains(new Vector2Int(x, y))
                            ? merged.image[(y - source.y) * source.width + x - source.x].a
                            : (byte)0;
                        pixels[y * atlas.width + x] = new Color32(255, 255, 255, alpha);
                    }
            }
            finally
            {
                merged.image.Dispose();
            }
            atlas.Apply(false, false);
            ctx.AddObjectToAsset("bitmap-atlas", atlas);
            var shader = Shader.Find("TextMeshPro/Mobile/Bitmap") ?? Shader.Find("UI/Default");
            var material = new Material(shader) { name = family + " Bitmap", mainTexture = atlas };
            ctx.AddObjectToAsset("bitmap-material", material);

            var face = new FaceInfo
            {
                familyName = family, styleName = "Regular", pointSize = FontHeight, scale = 1,
                lineHeight = FontHeight, ascentLine = FontBaseline, capLine = 18, meanLine = 14,
                descentLine = FontBaseline - FontHeight, underlineOffset = -2, underlineThickness = 1,
                strikethroughOffset = 7, strikethroughThickness = 1, superscriptSize = .6f, subscriptSize = .6f
            };
            var tmp = CreateFont<TMP_FontAsset>(family + " TMP", atlas);
            tmp.faceInfo = face;
            tmp.atlasPopulationMode = AtlasPopulationMode.Static;
            tmp.atlasTextures = new[] { atlas };
            tmp.material = material;
            var ui = CreateFont<Core.FontAsset>(family + " UI Toolkit", atlas);
            ui.faceInfo = face;
#pragma warning disable CS0618 // Hand-authored bitmap glyphs require Standard text generation and a static atlas.
            ui.atlasPopulationMode = Core.AtlasPopulationMode.Static;
            ui.atlasTextures = new[] { atlas };
            ui.material = material;

            foreach (var (code, cell) in glyphs)
            {
                var rect = InkBounds(atlas, cell);
                var metrics = new GlyphMetrics(rect.width, rect.height, rect.x - cell.x,
                    FontBaseline - (atlas.height - rect.y - rect.height - cell.y), cell.width);
                var glyph = new Glyph(code + 1, metrics, rect, 1, 0);
                tmp.glyphTable.Add(glyph);
                tmp.characterTable.Add(new TMP_Character(code, tmp, glyph));
                ui.glyphTable.Add(glyph);
                ui.characterTable.Add(new Core.Character(code, ui, glyph));
            }
#pragma warning restore CS0618
            tmp.ReadFontAssetDefinition();
            ui.ReadFontAssetDefinition();
            ctx.AddObjectToAsset("bitmap-tmp", tmp);
            ctx.AddObjectToAsset("bitmap-uitk", ui);
        }

        // Unity exposes these metrics as internal setters in both text implementations.
        static T CreateFont<T>(string label, Texture2D atlas) where T : ScriptableObject
        {
            var font = ScriptableObject.CreateInstance<T>();
            font.name = label;
            using var serialized = new SerializedObject(font);
            serialized.FindProperty("m_Version").stringValue = "1.1.0";
            serialized.FindProperty("m_AtlasWidth").intValue = atlas.width;
            serialized.FindProperty("m_AtlasHeight").intValue = atlas.height;
            serialized.FindProperty("m_AtlasRenderMode").intValue = (int)GlyphRenderMode.RASTER;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return font;
        }

        static GlyphRect InkBounds(Texture2D atlas, RectInt cell)
        {
            var pixels = atlas.GetRawTextureData<Color32>();
            var minX = cell.xMax;
            var maxX = cell.x;
            var minY = atlas.height - cell.y;
            var maxY = atlas.height - cell.yMax;
            for (var y = atlas.height - cell.yMax; y < atlas.height - cell.y; ++y)
                for (var x = cell.x; x < cell.xMax; ++x)
                {
                    if (pixels[y * atlas.width + x].a == 0)
                        continue;
                    minX = Math.Min(minX, x);
                    minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x + 1);
                    maxY = Math.Max(maxY, y + 1);
                }
            return maxX <= minX ? new GlyphRect(cell.x, atlas.height - cell.yMax, 0, 0)
                : new GlyphRect(minX, minY, maxX - minX, maxY - minY);
        }
    }
}
