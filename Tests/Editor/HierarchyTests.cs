using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.U2D.Aseprite;
using UnityEngine.UIElements;

namespace UnityEditor.U2D.Aseprite.Tests
{
    public class HierarchyTests
    {
        [Test]
        public void WorldFolderComposesChildrenUsingNativeSliceAndKeepsHiddenParts()
        {
            var package = PackageManager.PackageInfo.FindForAssembly(typeof(AsepriteImporter).Assembly);
            var path = $"Assets/Assembly-{Guid.NewGuid():N}.aseprite";
            try
            {
                File.Copy(Path.Combine(package.resolvedPath, "Tests~", "Fixtures", "Hierarchy.aseprite"), path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (AsepriteImporter)AssetImporter.GetAtPath(path);
                importer.hierarchy.world = importer.hierarchy.compositeChildren = true;
                importer.hierarchy.roots = new[] { "Menu" };
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                var menu = assets.OfType<GameObject>().Single(o => o.name == "Menu" && !o.transform.parent);
                Assert.AreEqual(2, menu.transform.childCount);
                Assert.IsFalse(menu.transform.Find("Label").gameObject.activeSelf);
                var box = menu.transform.Find("Box").GetComponent<SpriteRenderer>();
                Assert.AreSame(assets.OfType<Sprite>().Single(s => s.name == "Box"), box.sprite);
                Assert.AreEqual(SpriteDrawMode.Sliced, box.drawMode);
                Assert.AreEqual(new Vector4(1, 3, 4, 2), box.sprite.border);
                Assert.AreEqual(new Vector2(4, 6), box.sprite.pivot);
                Assert.AreEqual(new Vector3(7, -8, 0) / box.sprite.pixelsPerUnit, box.transform.localPosition);
                var ids = new UnityEngine.Object[] { menu, box, box.sprite }.Select(GlobalObjectId.GetGlobalObjectIdSlow).ToArray();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                foreach (var id in ids) Assert.IsTrue(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test]
        public void NestedSlicesRasterFallbackAndStableReferences()
        {
            var root = PackageManager.PackageInfo.FindForAssembly(typeof(AsepriteImporter).Assembly).resolvedPath;
            var fixtures = Path.Combine(root, "Tests~", "Fixtures");
            var path = $"Assets/Layout-{Guid.NewGuid():N}.aseprite";
            try
            {
                File.Copy(Path.Combine(fixtures, "Hierarchy.aseprite"), path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                Assert.IsNull(AssetDatabase.LoadAssetAtPath<AsepriteTemplate>(path));
                var importer = (AsepriteImporter)AssetImporter.GetAtPath(path);
                using var settings = new SerializedObject(importer);
                settings.FindProperty("m_TextureImporterSettings.m_IsReadable").intValue = 1;
                settings.ApplyModifiedPropertiesWithoutUndo();
                importer.hierarchy.world = importer.hierarchy.canvas = importer.hierarchy.toolkit = true;
                importer.hierarchy.roots = new[] { "#menu" };
                importer.SaveAndReimport();

                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                var template = assets.OfType<AsepriteTemplate>().Single();
                Assert.AreEqual(4, template.nodes.Length);
                var caption = template.nodes.Single(n => n.id == "caption");
                Assert.IsFalse(caption.visible);
                Assert.IsNull(caption.font);
                Assert.IsNotNull(caption.sprite);
                var page = template.nodes.Single(n => n.id == "page");
                Assert.AreEqual("box", template.nodes[page.parent].id);
                Assert.AreEqual(new Vector2(7, 8), page.pivot);
                foreach (var sprite in new[] { page.sprite, assets.OfType<Sprite>().Single(s => s.name == "Box") })
                {
                    Assert.AreEqual(new Vector2(4, 6), sprite.pivot);
                    Assert.AreEqual(new Vector4(1, 3, 4, 2), sprite.border);
                    Assert.AreEqual(0, sprite.texture.GetPixel(0, 0).a);
                    Assert.AreEqual(85, ((Color32)sprite.texture.GetPixel(1, 7)).a, sprite.name);
                }

                var view = template.Instantiate();
                Assert.AreEqual(2, view.Q("page").style.unitySliceTop.value);
                Assert.AreEqual(DisplayStyle.None, view.Q("caption").style.display.value);
                var world = assets.OfType<GameObject>().Single(g => g.name == "World Layout");
                var canvas = assets.OfType<GameObject>().Single(g => g.name == "Canvas Layout");
                var renderer = world.transform.Find("menu/box/page").GetComponent<SpriteRenderer>();
                var image = canvas.transform.Find("menu/box/page").GetComponent<UnityEngine.UI.Image>();
                Assert.AreEqual(SpriteDrawMode.Sliced, renderer.drawMode);
                Assert.AreEqual(UnityEngine.UI.Image.Type.Sliced, image.type);
                Assert.IsFalse(canvas.transform.Find("menu/caption").gameObject.activeSelf);
                var ids = new UnityEngine.Object[] { template, page.sprite, world, canvas, renderer, image, image.transform }
                    .Select(GlobalObjectId.GetGlobalObjectIdSlow).ToArray();
                File.Copy(Path.Combine(fixtures, "HierarchyChanged.aseprite"), path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                foreach (var id in ids)
                    Assert.IsTrue(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id), id.ToString());
                var updated = AssetDatabase.LoadAssetAtPath<AsepriteTemplate>(path);
                Assert.AreEqual("Updated", updated.nodes.Single(n => n.id == "page").name);
                Assert.AreEqual("caption", updated.nodes[1].id);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
