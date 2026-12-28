using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>A die that shows one face, with pips in the element's text colour.</summary>
    [UxmlElement]
    public partial class DieView : VisualElement
    {
        // The nine places for pips, row by row, that each face uses.
        private static readonly string[] Faces =
        {
            "000010000", "100000001", "100010001", "101000101", "101010101", "101101101"
        };

        private int _value = 1;

        public int Value
        {
            get => _value;
            set
            {
                _value = Mathf.Clamp(value, 1, 6);
                MarkDirtyRepaint();
            }
        }

        public DieView()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("rolling-die");
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width < 1 || rect.height < 1)
                return;

            Painter2D painter = context.painter2D;
            painter.fillColor = resolvedStyle.color;
            string face = Faces[_value - 1];
            for (int i = 0; i < face.Length; i++)
            {
                if (face[i] == '0')
                    continue;
                var centre = new Vector2(
                    rect.x + rect.width * (0.25f + 0.25f * (i % 3)),
                    rect.y + rect.height * (0.25f + 0.25f * (i / 3)));
                painter.BeginPath();
                painter.Arc(centre, rect.width * 0.09f, 0, 360);
                painter.Fill();
            }
        }
    }
}
