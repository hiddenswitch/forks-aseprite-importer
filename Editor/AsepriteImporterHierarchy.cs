using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using TMPro;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Core = UnityEngine.TextCore.Text;
using Template = UnityEngine.U2D.Aseprite.AsepriteTemplate;

namespace UnityEditor.U2D.Aseprite
{
    public partial class AsepriteImporter
    {
        [Serializable]
        public class HierarchySettings
        {
            public bool world, canvas, toolkit;
            [Tooltip("World only. Emit one prefab per selected folder. Its immediate children are movable sprites composed from their visible descendants.")]
            public bool compositeChildren;
            [Tooltip("Full, case-sensitive layer or group paths separated by /, or #metadata-id")]
            public string[] roots = Array.Empty<string>();
            [Tooltip("Only project fonts explicitly cleared for redistribution. Match by SHA-256.")]
            public Font[] licensedFonts = Array.Empty<Font>();
            [Tooltip("Additional glyphs to bake beyond printable ASCII and the original text.")]
            public string extraCharacters;
        }

        [SerializeField] HierarchySettings m_Hierarchy = new();
        public HierarchySettings hierarchy => m_Hierarchy;

        [Serializable]
        class Metadata
        {
#pragma warning disable 0649
            public string id, text, font, fontSha256, color, align, verticalAlign;
            public int[] pivot, rect, margins;
            public int size, lineHeight;
            public bool antialias;
#pragma warning restore 0649
        }

        static Metadata ReadMetadata(AssetImportContext ctx, string data)
        {
            const string text = "besprited:text:v1\n", node = "besprited:node:v1\n";
            if (data != null && (data.StartsWith(text, StringComparison.Ordinal) || data.StartsWith(node, StringComparison.Ordinal)))
            {
                try
                {
                    var m = JsonUtility.FromJson<Metadata>(data.Substring(data.IndexOf('\n') + 1));
                    if (m != null)
                    {
                        if (data.StartsWith(node, StringComparison.Ordinal)) m.text = null;
                        return m;
                    }
                }
                catch (ArgumentException) { }
                ctx?.LogImportWarning("Malformed Besprited metadata. Keeping raster artwork.");
            }
            return new Metadata();
        }

        internal IEnumerable<(string path, string selector)> HierarchyChoices()
        {
            using var file = AsepriteReader.ReadFile(assetPath);
            var stack = new List<string>();
            foreach (var layer in file.frameData.SelectMany(f => f.chunks).OfType<LayerChunk>())
            {
                stack.RemoveRange(layer.childLevel, stack.Count - layer.childLevel);
                stack.Add(layer.name);
                var path = string.Join("/", stack);
                var id = ReadMetadata(null, layer.dataChunk?.text).id;
                if (string.IsNullOrWhiteSpace(id) && layer.uuid != UUID.zero) id = layer.uuid.ToString();
                yield return (path, string.IsNullOrWhiteSpace(id) ? path : "#" + id);
            }
        }

        void ImportHierarchy(AssetImportContext ctx, List<Layer> layers)
        {
            if (!hierarchy.world && !hierarchy.canvas && !hierarchy.toolkit) return;
            var source = m_AsepriteFile.frameData.SelectMany(f => f.chunks).OfType<LayerChunk>().ToArray();
            var slices = m_AsepriteFile.frameData.SelectMany(f => f.chunks).OfType<SliceChunk>().ToArray();
            if (hierarchy.world && hierarchy.compositeChildren)
            {
                ImportWorldGroups(ctx, layers, source, slices);
                if (!hierarchy.canvas && !hierarchy.toolkit) return;
            }
            var metadataByLayer = source.Select(l => ReadMetadata(ctx, l.dataChunk?.text)).ToArray();
            var paths = new string[layers.Count];
            var selected = new List<(Layer layer, string id, int parentNode)>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var map = new Dictionary<int, int>();
            foreach (var layer in layers)
            {
                int i = layer.index, parent = layer.parentIndex;
                var path = paths[i] = (parent < 0 ? "" : paths[parent] + "/") + layer.name;
                var metadata = metadataByLayer[i];
                var id = !string.IsNullOrWhiteSpace(metadata.id) ? metadata.id :
                    source[i].uuid != UUID.zero ? source[i].uuid.ToString() : Hash128.Compute(path).ToString();
                if (!map.TryGetValue(parent, out var parentNode))
                {
                    parentNode = -1;
                    if (!hierarchy.roots.Contains(path) && !hierarchy.roots.Contains("#" + id)) continue;
                }
                if (!ids.Add(id)) throw new InvalidDataException("Duplicate hierarchy ID " + id);
                map.Add(i, selected.Count);
                selected.Add((layer, id, parentNode));
            }

            // All selected strings must be known before freezing the first shared atlas.
            var glyphsByHash = selected.Select(entry => metadataByLayer[entry.layer.index])
                .Where(m => m.text != null && !string.IsNullOrEmpty(m.fontSha256))
                .GroupBy(m => m.fontSha256, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => string.Concat(g.Select(m => m.text)), StringComparer.OrdinalIgnoreCase);
            var nodes = new List<Template.Node>();
            var fonts = new Dictionary<string, (TMP_FontAsset tmp, Core.FontAsset core)>();
            var labels = new Dictionary<string, TMP_FontAsset>();
            foreach (var (layer, id, parentNode) in selected)
            {
                int i = layer.index, parent = layer.parentIndex;
                var path = paths[i];
                var metadata = metadataByLayer[i];
                var n = new Template.Node
                {
                    name = layer.name, id = id, parent = parentNode,
                    visible = parentNode < 0 ? ImportUtilities.IsLayerVisible(i, in layers) : (layer.layerFlags & LayerFlags.Visible) != 0
                };
                nodes.Add(n);
                var key = slices.FirstOrDefault(s => layer.name == "Slice - " + s.name)?.keys.LastOrDefault(k => k.frame == 0);
                var pivot = metadata.pivot is { Length: 2 } p ? new Vector2(p[0], p[1]) : (Vector2?)null;
                if (key is { } k && k.bounds.width > 0)
                {
                    n.bounds = new Rect(k.bounds.position, k.bounds.size);
                    if (k.pivot.HasValue) pivot ??= k.bounds.position + k.pivot.Value;
                }
                if (layer.layerType == LayerTypes.Group)
                {
                    n.pivot = pivot ?? (n.bounds.width > 0 ? n.bounds.center : (Vector2)m_CanvasSize * .5f);
                    if (n.bounds.width == 0) n.bounds = new Rect(n.pivot, Vector2.zero);
                    continue;
                }

                var cell = layer.cells.FirstOrDefault(c => c.frameIndex == 0);
                if (metadata.text != null && TryLabel(ctx, metadata, n, fonts, labels, glyphsByHash))
                {
                    n.pivot = pivot ?? n.bounds.center;
                    n.color.a *= layer.opacity * (cell.image.IsCreated ? cell.opacity : 1);
                    continue;
                }
                if (metadata.text != null) ctx.LogImportWarning("Missing licensed font, bitmap shader, glyph or invalid text layout for " + path + ". Using raster.");
                if (!cell.image.IsCreated) { n.pivot = pivot ?? Vector2.zero; continue; }
                var r = cell.cellRect;
                var slice = parent < 0 ? null : slices.FirstOrDefault(s => layers[parent].name == "Slice - " + s.name);
                var frame = slice?.keys.LastOrDefault(k => k.frame == 0);
                var bounds = new RectInt(r.x, m_CanvasSize.y - r.yMax, r.width, r.height);
                var border = Vector4.zero;
                if (frame is { } first && first.bounds.width > 0 && first.bounds.height > 0)
                {
                    bounds = first.bounds;
                    if (first.pivot.HasValue) pivot ??= bounds.position + first.pivot.Value;
                    if (first.center is RectInt c && c.x >= 0 && c.y >= 0 && c.xMax <= bounds.width && c.yMax <= bounds.height)
                        border = new Vector4(c.x, bounds.height - c.yMax, bounds.width - c.xMax, c.y);
                }
                var w = bounds.width;
                var h = bounds.height;
                if (w > SystemInfo.maxTextureSize || h > SystemInfo.maxTextureSize || (long)w * h > int.MaxValue / 4)
                    throw new InvalidDataException("Oversize layer " + path);
                n.bounds = new Rect(bounds.position, bounds.size);
                n.pivot = pivot ?? n.bounds.center;
                var texture = new Texture2D(w, h, TextureFormat.RGBA32, false, !sRGBTexture)
                {
                    name = "Pixels " + id, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
                var pixels = texture.GetRawTextureData<Color32>();
                // Extraction has converted the cel rect to Y-up. Its pixel rows are still Y-down.
                var bottom = m_CanvasSize.y - bounds.yMax;
                for (int y = 0; y < h; ++y)
                for (int x = 0; x < w; ++x)
                {
                    var sx = x + bounds.x - r.x;
                    var sy = y + bottom - r.y;
                    pixels[y * w + x] = sx >= 0 && sx < r.width && sy >= 0 && sy < r.height
                        ? cell.image[(r.height - 1 - sy) * r.width + sx] : default;
                }
                texture.Apply(false, !m_TextureImporterSettings.readable);
                n.sprite = Sprite.Create(texture, new Rect(0, 0, w, h), RelativePivot(n), pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
                n.sprite.name = "Layer " + id;
                ctx.AddObjectToAsset("layer-texture:" + id, texture);
                ctx.AddObjectToAsset("layer-sprite:" + id, n.sprite);
            }
            if (nodes.Count == 0)
            {
                ctx.LogImportWarning("Choose a first-frame hierarchy root by path or #id.");
                return;
            }
            if (hierarchy.world && !hierarchy.compositeChildren) BuildPrefab(ctx, nodes, labels, false);
            if (hierarchy.canvas) BuildPrefab(ctx, nodes, labels, true);
            if (hierarchy.toolkit)
            {
                var template = ScriptableObject.CreateInstance<Template>();
                template.name = "UI Toolkit";
                template.nodes = nodes.ToArray();
                template.canvas = m_CanvasSize;
                ctx.AddObjectToAsset("layout:toolkit", template);
            }
        }

        bool TryLabel(AssetImportContext ctx, Metadata m, Template.Node n,
            Dictionary<string, (TMP_FontAsset tmp, Core.FontAsset core)> fonts, Dictionary<string, TMP_FontAsset> labels, Dictionary<string, string> glyphsByHash)
        {
            if (m.rect is not { Length: 4 } || m.rect[2] <= 0 || m.rect[3] <= 0 ||
                m.size < 1 || m.size > 128 || m.lineHeight < 1 || m.antialias ||
                string.IsNullOrEmpty(m.color) || !ColorUtility.TryParseHtmlString(m.color, out var color) ||
                !Shader.Find("TextMeshPro/Mobile/Bitmap")) return false;
            foreach (var font in hierarchy.licensedFonts)
            {
                if (!font) continue;
                var path = AssetDatabase.GetAssetPath(font);
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !File.Exists(path)) continue;
                ctx.DependsOnSourceAsset(path);
                using var sha = SHA256.Create();
                var hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                if (!hash.Equals(m.fontSha256, StringComparison.OrdinalIgnoreCase)) continue;
                var key = hash + "/" + m.size + "/" + m.lineHeight;
                if (!fonts.TryGetValue(key, out var pair))
                {
                    var tmp = TMP_FontAsset.CreateFontAsset(font, m.size, 1, GlyphRenderMode.RASTER_HINTED, 1024, 1024, AtlasPopulationMode.Dynamic, false);
                    var core = Core.FontAsset.CreateFontAsset(font, m.size, 1, GlyphRenderMode.RASTER_HINTED, 1024, 1024, Core.AtlasPopulationMode.Dynamic, false);
                    if (!tmp || !core) return false;
                    var glyphs = new string(Enumerable.Range(32, 95).Select(x => (char)x).ToArray()) + hierarchy.extraCharacters + glyphsByHash[hash].Replace("\n", "");
                    tmp.TryAddCharacters(glyphs);
                    core.TryAddCharacters(glyphs);
                    var face = tmp.faceInfo;
                    face.lineHeight = m.lineHeight;
                    face.ascentLine = face.capLine;
                    tmp.faceInfo = face;
                    core.faceInfo = face;
                    tmp.name = font.name + " TMP " + m.size;
                    core.name = font.name + " TextCore " + m.size;
                    tmp.atlasPopulationMode = AtlasPopulationMode.Static;
#pragma warning disable CS0618
                    core.atlasPopulationMode = Core.AtlasPopulationMode.Static;
#pragma warning restore CS0618
                    RegisterFont(ctx, "tmp:" + key, tmp, tmp.atlasTexture, tmp.material);
                    RegisterFont(ctx, "core:" + key, core, core.atlasTexture, core.material);
                    fonts[key] = pair = (tmp, core);
                }
                if (m.text.Any(c => c != '\n' && (!pair.tmp.HasCharacter(c) || !pair.core.HasCharacter(c)))) return false;
                labels.Add(n.id, pair.tmp);
                n.font = pair.core;
                n.text = m.text;
                n.size = m.size;
                n.bounds = new Rect(m.rect[0], m.rect[1], m.rect[2], m.rect[3]);
                n.color = color;
                // Left-aligned metadata anchors the first ink pixel, not the pen position.
                if (m.align == "left" && m.text.Length > 0 && pair.tmp.characterLookupTable.TryGetValue(m.text[0], out var first))
                    n.bearing = first.glyph.metrics.horizontalBearingX;
                if (m.margins is { Length: 4 } a) n.margins = new Vector4(a[0], a[1], a[2], a[3]);
                n.alignment = (TextAnchor)((m.verticalAlign == "bottom" ? 6 : m.verticalAlign == "middle" ? 3 : 0) +
                    (m.align == "right" ? 2 : m.align == "center" ? 1 : 0));
                return true;
            }
            return false;
        }

        static void RegisterFont(AssetImportContext ctx, string id, UnityEngine.Object font, Texture2D atlas, Material material)
        {
            atlas.filterMode = FilterMode.Point;
            atlas.name = font.name + " Atlas";
            material.name = font.name + " Material";
            ctx.AddObjectToAsset(id, font);
            ctx.AddObjectToAsset(id + ":atlas", atlas);
            ctx.AddObjectToAsset(id + ":material", material);
        }

        static Vector2 RelativePivot(Template.Node n) => n.bounds.width == 0 ? Vector2.zero :
            new Vector2((n.pivot.x - n.bounds.x) / n.bounds.width, 1 - (n.pivot.y - n.bounds.y) / n.bounds.height);

        void BuildPrefab(AssetImportContext ctx, List<Template.Node> nodes, Dictionary<string, TMP_FontAsset> labels, bool canvas)
        {
            var root = new GameObject(canvas ? "Canvas Layout" : "World Layout", typeof(RectTransform));
            ((RectTransform)root.transform).sizeDelta = m_CanvasSize;
            var children = new List<RectTransform>();
            foreach (var n in nodes)
            {
                var go = new GameObject(n.id, typeof(RectTransform));
                var rt = (RectTransform)go.transform;
                rt.SetParent(n.parent < 0 ? root.transform : children[n.parent], false);
                children.Add(rt);
                var offset = n.pivot - (n.parent < 0 ? (Vector2)m_CanvasSize * .5f : nodes[n.parent].pivot);
                rt.anchorMin = rt.anchorMax = ((RectTransform)rt.parent).pivot;
                rt.pivot = RelativePivot(n);
                rt.sizeDelta = n.bounds.size;
                rt.anchoredPosition = new Vector2(offset.x, -offset.y) / (canvas ? 1 : pixelsPerUnit);
                go.SetActive(n.visible);
                if (n.font)
                {
                    TMP_Text text = canvas ? go.AddComponent<TextMeshProUGUI>() : go.AddComponent<TextMeshPro>();
                    text.font = labels[n.id];
                    text.fontSharedMaterial = text.font.material;
                    text.fontSize = canvas ? n.size : n.size * 10;
                    text.margin = n.margins + new Vector4(-n.bearing, 0, n.bearing, 0);
                    text.richText = false;
                    text.textWrappingMode = TextWrappingModes.NoWrap;
                    text.overflowMode = TextOverflowModes.Overflow;
                    text.horizontalAlignment = (HorizontalAlignmentOptions)(1 << ((int)n.alignment % 3));
                    text.verticalAlignment = (VerticalAlignmentOptions)(256 << ((int)n.alignment / 3));
                    text.color = n.color;
                    text.text = n.text;
                    if (!canvas)
                    {
                        rt.localScale = Vector3.one / pixelsPerUnit;
                        go.GetComponent<MeshRenderer>().sortingOrder = children.Count;
                    }
                }
                else if (n.sprite)
                {
                    if (canvas)
                    {
                        var image = go.AddComponent<Image>();
                        image.sprite = n.sprite;
                        if (n.sprite.border != Vector4.zero) image.type = Image.Type.Sliced;
                    }
                    else
                    {
                        var renderer = go.AddComponent<SpriteRenderer>();
                        renderer.sprite = n.sprite;
                        if (n.sprite.border != Vector4.zero)
                        {
                            renderer.drawMode = SpriteDrawMode.Sliced;
                            renderer.size = n.bounds.size / pixelsPerUnit;
                        }
                        renderer.sortingOrder = children.Count;
                    }
                }
            }
            ctx.AddObjectToAsset(canvas ? "layout:canvas" : "layout:world", root);
        }
    }
}
