using System;
using UnityEngine.UIElements;
using UnityEngine.TextCore.Text;

namespace UnityEngine.U2D.Aseprite
{
    /// <summary>Portable first-frame UI Toolkit template. Each instance has independent live labels.</summary>
    public sealed class AsepriteTemplate : ScriptableObject
    {
        [Serializable]
        public class Node
        {
            public string id, name, text;
            public int parent;
            public bool visible;
            public Rect bounds;
            public Vector2 pivot;
            public Sprite sprite;
            public FontAsset font;
            public int size;
            public float bearing;
            public Vector4 margins;
            public Color color;
            public TextAnchor alignment;
        }

        public Node[] nodes;
        public Vector2 canvas;

        public VisualElement Instantiate()
        {
            var root = new VisualElement { name = name };
            root.style.width = canvas.x;
            root.style.height = canvas.y;
            var elements = new VisualElement[nodes.Length];
            for (var i = 0; i < nodes.Length; ++i)
            {
                var n = nodes[i];
                var parent = n.parent < 0 ? root : elements[n.parent];
                var offset = n.parent < 0 ? Vector2.zero : nodes[n.parent].bounds.position;
                var element = elements[i] = n.font ? new Label(n.text) { enableRichText = false } : new VisualElement();
                element.name = n.id;
                var s = element.style;
                s.position = Position.Absolute;
                s.left = n.bounds.x - offset.x;
                s.top = n.bounds.y - offset.y;
                s.width = n.bounds.width;
                s.height = n.bounds.height;
                s.transformOrigin = new TransformOrigin(n.pivot.x - n.bounds.x, n.pivot.y - n.bounds.y);
                if (!n.visible) s.display = DisplayStyle.None;
                if (n.sprite)
                {
                    s.backgroundImage = new StyleBackground(n.sprite);
                    var border = n.sprite.border;
                    s.unitySliceLeft = (int)border.x;
                    s.unitySliceBottom = (int)border.y;
                    s.unitySliceRight = (int)border.z;
                    s.unitySliceTop = (int)border.w;
                }
                if (n.font)
                {
                    s.translate = new Translate(-n.bearing, 0);
                    s.unityTextGenerator = TextGeneratorType.Standard;
                    s.unityFontDefinition = FontDefinition.FromSDFFont(n.font);
                    s.fontSize = n.size;
                    s.unityTextAlign = n.alignment;
                    s.whiteSpace = WhiteSpace.NoWrap;
                    s.color = n.color;
                    s.marginLeft = s.marginTop = s.marginBottom = s.marginRight = 0;
                    s.paddingLeft = n.margins.x + ((int)n.alignment % 3 == 1 ? 1 : 0);
                    s.paddingTop = n.margins.y;
                    s.paddingRight = n.margins.z;
                    s.paddingBottom = n.margins.w;
                }
                parent.Add(element);
            }
            return root;
        }
    }
}
