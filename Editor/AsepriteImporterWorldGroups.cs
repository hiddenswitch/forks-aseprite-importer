using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace UnityEditor.U2D.Aseprite
{
    public partial class AsepriteImporter
    {
        readonly HashSet<SliceChunk> m_ComposedSlices = new();

        // One prefab per selected assembly. Its root is the canvas origin (top left).
        // The state of an immediate child controls the instance, never its source pixels.
        void ImportWorldGroups(AssetImportContext ctx, List<Layer> layers, LayerChunk[] source, SliceChunk[] slices)
        {
            var paths = new string[layers.Count];
            var names = new HashSet<string>();
            foreach (var root in layers)
            {
                int index = root.index;
                var path = paths[index] = (root.parentIndex < 0 ? "" : paths[root.parentIndex] + "/") + root.name;
                if (root.layerType != LayerTypes.Group) continue;
                var id = source[index].uuid != UUID.zero ? source[index].uuid.ToString() : Hash128.Compute(path).ToString();
                if (!hierarchy.roots.Contains(path) && !hierarchy.roots.Contains("#" + id) &&
                    !hierarchy.roots.Contains("#" + ReadMetadata(null, source[index].dataChunk?.text).id)) continue;
                if (!names.Add(root.name)) throw new InvalidDataException("Duplicate world prefab name: " + root.name);
                var prefab = new GameObject(root.name);
                var children = new HashSet<string>();
                foreach (var part in layers.Where(l => l.parentIndex == index))
                {
                    var slice = slices.FirstOrDefault(s => s.name == part.name || "Slice - " + s.name == part.name);
                    var name = slice?.name ?? part.name;
                    if (!children.Add(name)) throw new InvalidDataException("Duplicate child of " + path + ": " + name);
                    var branch = new HashSet<int> { part.index };
                    var selected = new List<Layer> { part };
                    foreach (var l in layers)
                    {
                        if (!branch.Contains(l.parentIndex) || (l.layerFlags & LayerFlags.Visible) == 0) continue;
                        branch.Add(l.index);
                        selected.Add(l);
                    }
                    if (!CellTasks.GetAllCellsPerFrame(selected).TryGetValue(0, out var cells)) continue;
                    var merged = CellTasks.MergeCells(new Dictionary<int, List<Cell>> { [0] = cells }, name)[0];
                    try
                    {
                        RectInt rect = merged.cellRect;
                        rect.y = m_CanvasSize.y - rect.yMax;
                        if (rect.xMax <= 0 || rect.yMax <= 0 || rect.xMin >= m_CanvasSize.x || rect.yMin >= m_CanvasSize.y) continue;
                        rect.xMin = Math.Max(0, rect.xMin);
                        rect.yMin = Math.Max(0, rect.yMin);
                        rect.xMax = Math.Min(m_CanvasSize.x, rect.xMax);
                        rect.yMax = Math.Min(m_CanvasSize.y, rect.yMax);
                        var key = new SliceChunk.Key(rect);
                        var spriteId = "part:" + (source[part.index].uuid != UUID.zero
                            ? source[part.index].uuid.ToString() : Hash128.Compute(path + "/" + name).ToString());
                        if (slice != null)
                        {
                            key = slice.keys.LastOrDefault(k => k.frame == 0);
                            if (key.bounds.width <= 0 || key.bounds.height <= 0) continue;
                            if (m_AsepriteFile.noOfFrames == 1)
                            {
                                if (!m_ComposedSlices.Add(slice)) throw new InvalidDataException("Ambiguous slice " + name);
                                spriteId = name;
                            }
                        }
                        var sprite = RegisterSlice(ctx, name, key, merged, spriteId);
                        if (!sprite) continue;
                        var child = new GameObject(name);
                        child.transform.SetParent(prefab.transform, false);
                        child.transform.localPosition = new Vector3(key.bounds.x + sprite.pivot.x,
                            sprite.pivot.y - key.bounds.yMax, 0) / pixelsPerUnit;
                        var renderer = child.AddComponent<SpriteRenderer>();
                        renderer.sprite = sprite;
                        renderer.sortingOrder = child.transform.GetSiblingIndex();
                        if (sprite.border != Vector4.zero)
                        {
                            renderer.drawMode = SpriteDrawMode.Sliced;
                            renderer.size = sprite.rect.size / pixelsPerUnit;
                        }
                        child.SetActive((part.layerFlags & LayerFlags.Visible) != 0);
                    }
                    finally { if (merged.image.IsCreated) merged.image.Dispose(); }
                }
                ctx.AddObjectToAsset("world-group:" + id, prefab);
            }
            if (names.Count == 0) ctx.LogImportWarning("Select at least one folder for World prefabs.");
        }
    }
}
