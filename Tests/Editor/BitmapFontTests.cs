#pragma warning disable CS0618 // Test the static Standard text generator API on Unity 6000.6.
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UIElements;
using Core = UnityEngine.TextCore.Text;

namespace UnityEditor.U2D.Aseprite.Tests
{
    public class BitmapFontTests
    {
        [Test]
        public void IndexedFacesKeepTheirPaletteAndSeparateReferences()
        {
            var root = PackageManager.PackageInfo.FindForAssembly(typeof(AsepriteImporter).Assembly).resolvedPath;
            var prefix = "Assets/FontTest-" + Guid.NewGuid().ToString("N");
            var styles = new[] { "Regular", "Italic" };
            string PathFor(string style) => prefix + style + ".font.aseprite";
            try
            {
                foreach (var style in styles)
                    File.Copy(Path.Combine(root, "Tests~", "Fixtures", $"TestLCD{style}.font.aseprite"), PathFor(style));

                var ids = new GlobalObjectId[2][];
                for (var pass = 0; pass < 2; ++pass)
                for (var i = 0; i < styles.Length; ++i)
                {
                    var path = PathFor(styles[i]);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                    var tmp = assets.OfType<TMP_FontAsset>().Single();
                    var core = assets.OfType<Core.FontAsset>().Single();
                    var atlas = tmp.atlasTexture;
                    var current = new UnityEngine.Object[] { tmp, core, tmp.material, atlas }
                        .Select(GlobalObjectId.GetGlobalObjectIdSlow).ToArray();
                    if (pass != 0) CollectionAssert.AreEqual(ids[i], current);
                    ids[i] = current;
                    Assert.AreEqual("TestLCD", tmp.faceInfo.familyName);
                    Assert.AreEqual(styles[i], tmp.faceInfo.styleName);
                    Assert.AreEqual(styles[i], core.faceInfo.styleName);
                    Assert.AreEqual(GlyphRenderMode.COLOR_HINTED, core.atlasRenderMode);
                    Assert.AreEqual(GlyphRenderMode.COLOR_HINTED, tmp.atlasRenderMode);
                    Assert.AreEqual("UI/Default", tmp.material.shader.name);
                    Assert.AreEqual(atlas, core.atlasTexture);
                    Assert.AreEqual(atlas, tmp.material.mainTexture);
                    var glyph = tmp.characterLookupTable[65].glyph;
                    Assert.AreEqual(14, glyph.metrics.horizontalAdvance);
                    Assert.AreEqual(18, glyph.metrics.horizontalBearingY);
                    Assert.AreEqual(glyph.metrics, core.characterLookupTable[65].glyph.metrics);
                    Assert.AreEqual(7 + i * 3, glyph.metrics.width);
                    Assert.AreEqual(new Color32(61, 122, 210, 255), (Color32)atlas.GetPixel(11 + i * 3, 23));
                    Assert.AreEqual(new Color32(227, 168, 73, 255), (Color32)atlas.GetPixel(17 + i * 3, 23));
                    Assert.AreEqual(new Color32(255, 0, 0, 85), (Color32)atlas.GetPixel(11, 5));
                    Assert.AreEqual(0, atlas.GetPixel(0, 0).a);
                }
                Assert.IsFalse(ids[0].Intersect(ids[1]).Any());
            }
            finally
            {
                foreach (var style in styles) AssetDatabase.DeleteAsset(PathFor(style));
            }
        }

        [Test]
        public void FontCellsProduceStableStaticAssets()
        {
            var root = PackageManager.PackageInfo.FindForAssembly(typeof(AsepriteImporter).Assembly).resolvedPath;
            var path = "Assets/FontTest-" + Guid.NewGuid().ToString("N") + ".font.aseprite";
            try
            {
                File.Copy(Path.Combine(root, "Tests~", "Fixtures", "Demo.font.aseprite"), path);
                GlobalObjectId[] ids = null;
                for (var pass = 0; pass < 2; ++pass)
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                    var tmp = assets.OfType<TMP_FontAsset>().Single();
                    var ui = assets.OfType<Core.FontAsset>().Single();
                    var current = new[] { GlobalObjectId.GetGlobalObjectIdSlow(tmp), GlobalObjectId.GetGlobalObjectIdSlow(ui) };
                    if (ids != null)
                        CollectionAssert.AreEqual(ids, current);
                    ids = current;
                    Assert.AreEqual(ui, FontDefinition.FromSDFFont(ui).fontAsset);
                    Assert.AreEqual(AtlasPopulationMode.Static, tmp.atlasPopulationMode);
                    Assert.AreEqual(Core.AtlasPopulationMode.Static, ui.atlasPopulationMode);
                    Assert.AreEqual(GlyphRenderMode.RASTER, tmp.atlasRenderMode);
                    Assert.AreEqual(GlyphRenderMode.RASTER, ui.atlasRenderMode);
                    Assert.AreEqual(26, ui.faceInfo.pointSize);
                    Assert.AreEqual(20, tmp.faceInfo.ascentLine);
                    Assert.AreEqual(tmp.atlasTexture, ui.atlasTexture);
                    Assert.AreEqual(FilterMode.Point, tmp.atlasTexture.filterMode);
                    Assert.AreEqual(ui.atlasTexture, ui.material.mainTexture);
                    Assert.AreEqual(tmp.atlasTexture, tmp.material.mainTexture);
                    foreach (uint code in new uint[] { 32, 65, 103, 0x1F34B })
                    {
                        var glyph = tmp.characterLookupTable[code].glyph;
                        Assert.AreEqual(glyph.metrics, ui.characterLookupTable[code].glyph.metrics);
                        Assert.AreEqual(glyph.glyphRect, ui.characterLookupTable[code].glyph.glyphRect);
                    }
                    var space = tmp.characterLookupTable[32].glyph;
                    Assert.AreEqual(8, space.metrics.horizontalAdvance);
                    Assert.AreEqual(0, space.glyphRect.width);
                    var upper = tmp.characterLookupTable[65].glyph;
                    Assert.AreEqual(12, upper.metrics.horizontalAdvance);
                    Assert.AreEqual(1, upper.metrics.horizontalBearingX);
                    Assert.AreEqual(18, upper.metrics.horizontalBearingY);
                    Assert.AreEqual(32, upper.glyphRect.y);
                    var lower = ui.characterLookupTable[103].glyph;
                    Assert.AreEqual(1, lower.glyphRect.y);
                    Assert.AreEqual(23, lower.metrics.height);
                    Assert.AreEqual(1, ui.atlasTexture.GetPixel(1, 1).a);
                    Assert.AreEqual(0, ui.atlasTexture.GetPixel(0, 1).a);
                    Assert.AreEqual(new Color32(255, 255, 255, 0), (Color32)ui.atlasTexture.GetPixel(0, 1));
                }
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
