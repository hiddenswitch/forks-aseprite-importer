using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace UnityEditor.U2D.Aseprite
{
    public partial class AsepriteImporter
    {
        // Run before individual-layer buffers are flipped or merged. Never mutate the source cells.
        void ImportSlices(AssetImportContext ctx, List<Layer> layers, List<Layer> groups)
        {
            var slices = m_AsepriteFile.frameData.SelectMany(f => f.chunks).OfType<SliceChunk>().ToList();
            if (System.IO.Path.GetFileNameWithoutExtension(ctx.assetPath).EndsWith(".font", StringComparison.OrdinalIgnoreCase))
            {
                ImportBitmapFont(ctx, layers, slices);
                return;
            }
            if (slices.Count == 0 || importMode == FileImportModes.TileSet)
                return;

            var names = new HashSet<string>(StringComparer.Ordinal);
            var requests = new Dictionary<int, List<(string name, SliceChunk.Key key, int frame)>>();
            foreach (var slice in slices)
            {
                if (m_ComposedSlices.Contains(slice)) continue;
                var group = groups.Find(l => l.name == "Slice - " + slice.name);
                if (group != null && !layers.Contains(group))
                    continue;
                var scope = group?.index ?? -1;
                if (!requests.TryGetValue(scope, out var list))
                    requests.Add(scope, list = new List<(string, SliceChunk.Key, int)>());

                var keyIndex = -1;
                for (var frame = 0; frame < m_AsepriteFile.noOfFrames; ++frame)
                {
                    while (keyIndex + 1 < slice.keys.Count && slice.keys[keyIndex + 1].frame <= frame)
                        ++keyIndex;
                    if (keyIndex < 0)
                        continue;
                    var key = slice.keys[keyIndex];
                    if (key.bounds.width == 0 || key.bounds.height == 0)
                        continue;
                    var stem = string.IsNullOrEmpty(slice.name) ? "Slice" : slice.name;
                    if (m_AsepriteFile.noOfFrames > 1)
                        stem += $" [{frame}]";
                    var id = stem;
                    for (var n = 2; !names.Add(id); ++n)
                        id = $"{stem} ({n})";
                    list.Add((id, key, frame));
                }
            }

            foreach (var scope in requests)
            {
                var selected = layers;
                if (scope.Key >= 0)
                {
                    // Aseprite serializes parents before their children.
                    var indices = new HashSet<int> { scope.Key };
                    selected = new List<Layer>();
                    foreach (var layer in layers)
                    {
                        if (!indices.Contains(layer.parentIndex))
                            continue;
                        indices.Add(layer.index);
                        selected.Add(layer);
                    }
                }
                var frames = CellTasks.GetAllCellsPerFrame(selected);
                foreach (var batch in scope.Value.GroupBy(r => r.frame))
                {
                    var merged = default(Cell);
                    if (frames.TryGetValue(batch.Key, out var sources))
                        merged = CellTasks.MergeCells(new Dictionary<int, List<Cell>> { [batch.Key] = sources }, "Slice")[0];
                    try
                    {
                        foreach (var request in batch)
                            RegisterSlice(ctx, request.name, request.key, merged);
                    }
                    finally
                    {
                        if (merged.image.IsCreated)
                            merged.image.Dispose();
                    }
                }
            }
        }

        Sprite RegisterSlice(AssetImportContext ctx, string id, SliceChunk.Key key, Cell merged, string assetId = null)
        {
            var bounds = key.bounds;
            var w = bounds.width;
            var h = bounds.height;
            if (w > SystemInfo.maxTextureSize || h > SystemInfo.maxTextureSize || (long)w * h > int.MaxValue / 4)
            {
                ctx.LogImportWarning($"Skipping oversized slice '{id}' ({w} x {h}).");
                return null;
            }

            var border = Vector4.zero;
            if (key.center is RectInt c)
            {
                if (c.x >= 0 && c.y >= 0 && c.width <= w - c.x && c.height <= h - c.y)
                    border = new Vector4(c.x, h - c.yMax, w - c.xMax, c.y);
                else
                    ctx.LogImportWarning($"Ignoring out-of-bounds nine-patch center on '{id}'.");
            }
            var pivot = key.pivot is Vector2Int p
                ? new Vector2((float)p.x / w, 1f - (float)p.y / h)
                : new Vector2(.5f, .5f);

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false, !sRGBTexture)
            {
                name = id + " (slice texture)",
                filterMode = filterMode,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = texture.GetRawTextureData<Color32>();
            for (var i = 0; i < pixels.Length; ++i)
                pixels[i] = default;
            // Preserve transparent margins, including portions extending beyond the canvas.
            var src = merged.cellRect;
            var left = Math.Max(0, Math.Max(src.x, bounds.x));
            var bottom = Math.Max(0L, Math.Max(src.y, (long)m_CanvasSize.y - bounds.y - h));
            var right = Math.Min(m_CanvasSize.x, Math.Min(src.xMax, (long)bounds.x + w));
            var top = Math.Min(m_CanvasSize.y, Math.Min(src.yMax, (long)m_CanvasSize.y - bounds.y));
            if (right > left)
            {
                for (var y = bottom; y < top; ++y)
                {
                    var source = (int)(y - src.y) * src.width + left - src.x;
                    var dest = (int)(y - m_CanvasSize.y + bounds.y + h) * w + left - bounds.x;
                    NativeArray<Color32>.Copy(merged.image, source, pixels, dest, (int)right - left);
                }
            }
            texture.Apply(false, !m_TextureImporterSettings.readable);
            var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), pivot, pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            sprite.name = id;
            assetId ??= id;
            ctx.AddObjectToAsset("slice-texture:" + assetId, texture);
            ctx.AddObjectToAsset("slice-sprite:" + assetId, sprite);
            return sprite;
        }
    }
}
