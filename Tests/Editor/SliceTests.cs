using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UnityEditor.U2D.Aseprite.Tests
{
    public class SliceTests
    {
        string m_Path;

        Sprite[] Import(string file)
        {
            var root = PackageManager.PackageInfo.FindForAssembly(typeof(AsepriteImporter).Assembly).resolvedPath;
            m_Path = "Assets/SliceTest-" + Guid.NewGuid().ToString("N") + Path.GetExtension(file);
            File.Copy(Path.Combine(root, "Tests~", "Fixtures", file), m_Path);
            AssetDatabase.ImportAsset(m_Path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (AsepriteImporter)AssetImporter.GetAtPath(m_Path);
            var settings = new SerializedObject(importer);
            settings.FindProperty("m_TextureImporterSettings.m_IsReadable").intValue = 1;
            settings.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();
            return AssetDatabase.LoadAllAssetsAtPath(m_Path).OfType<Sprite>().ToArray();
        }

        [TearDown]
        public void RemoveAsset()
        {
            if (m_Path != null)
                AssetDatabase.DeleteAsset(m_Path);
        }

        [TestCase("Aseprite.aseprite")]
        [TestCase("Besprited.ase")]
        public void BordersPivotsPixelsAndStableIds(string file)
        {
            var all = Import(file);
            var sprite = all.Single(s => s.name == "Café");
            Assert.AreEqual(new Vector2(9, 8), sprite.rect.size);
            Assert.AreEqual(new Vector4(2, 2, 3, 1), sprite.border);
            Assert.AreEqual(new Vector2(3, 6), sprite.pivot);
            Assert.AreEqual(Color.red, sprite.texture.GetPixel(1, 6));
            Assert.AreEqual(Color.blue, sprite.texture.GetPixel(6, 2));
            Assert.AreEqual(0, sprite.texture.GetPixel(0, 0).a);
            var clip = all.Single(s => s.name == "Clip");
            Assert.AreEqual(Vector4.zero, clip.border);
            Assert.AreEqual(0, clip.texture.GetPixel(0, 4).a);
            Assert.AreEqual(1, clip.texture.GetPixel(1, 2).a);
            Assert.AreEqual(new Vector2(1, 1), all.Single(s => s.name == "Pivot").pivot);
            var panel = all.Single(s => s.name == "Panel");
            Assert.AreEqual(new Vector4(1, 2, 3, 2), panel.border);
            Assert.AreEqual(new Vector2(3.5f, 4), panel.pivot);
            var id = GlobalObjectId.GetGlobalObjectIdSlow(sprite);
            AssetDatabase.ImportAsset(m_Path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var reloaded = AssetDatabase.LoadAllAssetsAtPath(m_Path).OfType<Sprite>().Single(s => s.name == "Café");
            Assert.AreEqual(id, GlobalObjectId.GetGlobalObjectIdSlow(reloaded));
        }

        [Test]
        public void KeysPersistUntilChangedOrHidden()
        {
            var all = Import("Animated.aseprite");
            var frames = all.Where(s => s.name.StartsWith("Moving [", StringComparison.Ordinal)).OrderBy(s => s.name).ToArray();
            Assert.AreEqual(3, frames.Length);
            Assert.AreEqual(new Vector4(2, 2, 1, 1), frames[0].border);
            Assert.AreEqual(frames[0].border, frames[1].border);
            Assert.AreEqual(new Vector4(1, 3, 4, 2), frames[2].border);
            Assert.AreEqual(new Vector2(3, 4), frames[2].pivot);
            Assert.AreEqual("Moving [2]", frames[2].name);
        }
    }
}
