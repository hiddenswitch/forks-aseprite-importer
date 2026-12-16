using TMPro;
using UnityEngine;
using Core = UnityEngine.TextCore.Text;

namespace UnityEditor.U2D.Aseprite
{
    static class AsepriteFontExport
    {
        const string Command = "Assets/Export Aseprite Bitmap Font";

        [MenuItem(Command, true)]
        static bool CanExport() => Selection.activeObject is TMP_FontAsset or Core.FontAsset &&
            AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(Selection.activeObject)) is AsepriteImporter;

        [MenuItem(Command)]
        static void Export()
        {
            var source = Selection.activeObject;
            var path = EditorUtility.SaveFilePanelInProject("Export bitmap font", source.name, "asset", "Choose a new asset path");
            if (string.IsNullOrEmpty(path)) return;
            Export(source, AssetDatabase.GenerateUniqueAssetPath(path));
        }

        internal static void Export(Object source, string path)
        {
            var font = Object.Instantiate(source);
            font.name = source.name;
            var tmp = font as TMP_FontAsset;
            var core = font as Core.FontAsset;
            var atlas = Object.Instantiate(tmp ? tmp.atlasTexture : core.atlasTexture);
            var material = Object.Instantiate(tmp ? tmp.material : core.material);
            atlas.name = font.name + " Atlas";
            material.name = font.name + " Material";
            material.mainTexture = atlas;
            if (tmp)
            {
                tmp.atlasTextures = new[] { atlas };
                tmp.material = material;
            }
            else
            {
#pragma warning disable CS0618
                core.atlasTextures = new[] { atlas };
                core.material = material;
#pragma warning restore CS0618
            }
            AssetDatabase.CreateAsset(font, path);
            AssetDatabase.AddObjectToAsset(atlas, font);
            AssetDatabase.AddObjectToAsset(material, font);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            AssetDatabase.ImportAsset(path);
        }
    }
}
