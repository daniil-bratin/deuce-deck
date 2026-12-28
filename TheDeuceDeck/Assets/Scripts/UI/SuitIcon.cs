using TheDeucesDeck.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>
    /// Draws a suit as a shape in the element's text colour. Shapes stay sharp
    /// at any size and do not depend on a font containing suit symbols.
    /// </summary>
    public sealed class SuitIcon : VisualElement
    {
        private readonly CardSuit _suit;

        public SuitIcon(CardSuit suit)
        {
            _suit = suit;
            pickingMode = PickingMode.Ignore;
            AddToClassList("suit");
            generateVisualContent += Draw;
        }

        // Coordinates below are fractions of the icon, with y pointing down.
        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width < 1 || rect.height < 1)
                return;

            Painter2D painter = context.painter2D;
            painter.fillColor = resolvedStyle.color;
            Vector2 P(float x, float y) =>
                new(rect.x + x * rect.width, rect.y + y * rect.height);

            painter.BeginPath();
            switch (_suit)
            {
                case CardSuit.Hearts:
                    painter.MoveTo(P(.5f, .95f));
                    painter.BezierCurveTo(P(.35f, .8f), P(0, .6f), P(0, .32f));
                    painter.BezierCurveTo(P(0, 0), P(.42f, -.02f), P(.5f, .28f));
                    painter.BezierCurveTo(P(.58f, -.02f), P(1, 0), P(1, .32f));
                    painter.BezierCurveTo(P(1, .6f), P(.65f, .8f), P(.5f, .95f));
                    break;
                case CardSuit.Diamonds:
                    painter.MoveTo(P(.5f, 0));
                    painter.LineTo(P(.88f, .5f));
                    painter.LineTo(P(.5f, 1));
                    painter.LineTo(P(.12f, .5f));
                    break;
                case CardSuit.Spades:
                    painter.MoveTo(P(.5f, .02f));
                    painter.BezierCurveTo(P(.35f, .2f), P(0, .4f), P(0, .62f));
                    painter.BezierCurveTo(P(0, .9f), P(.38f, .9f), P(.47f, .68f));
                    painter.LineTo(P(.36f, .98f));
                    painter.LineTo(P(.64f, .98f));
                    painter.LineTo(P(.53f, .68f));
                    painter.BezierCurveTo(P(.62f, .9f), P(1, .9f), P(1, .62f));
                    painter.BezierCurveTo(P(1, .4f), P(.65f, .2f), P(.5f, .02f));
                    break;
                case CardSuit.Clubs:
                    foreach (Vector2 centre in new[] { P(.5f, .25f), P(.24f, .58f), P(.76f, .58f) })
                    {
                        painter.BeginPath();
                        painter.Arc(centre, .23f * rect.width, 0f, 360f);
                        painter.Fill();
                    }
                    painter.BeginPath();
                    painter.MoveTo(P(.38f, .35f));
                    painter.LineTo(P(.62f, .35f));
                    painter.LineTo(P(.54f, .7f));
                    painter.LineTo(P(.64f, .98f));
                    painter.LineTo(P(.36f, .98f));
                    painter.LineTo(P(.46f, .7f));
                    break;
            }
            painter.ClosePath();
            painter.Fill();
        }
    }
}
