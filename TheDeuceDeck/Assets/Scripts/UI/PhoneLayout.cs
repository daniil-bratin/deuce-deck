using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>
    /// Fits the table to a phone: larger text and buttons, and nothing under the
    /// notch, the rounded corners or the home bar. The table cloth still fills the screen.
    /// </summary>
    public static class PhoneLayout
    {
        /// <param name="safeArea">In screen pixels from the bottom left, like Screen.safeArea.</param>
        public static void Apply(VisualElement root, Rect safeArea, Vector2 screenSize)
        {
            VisualElement table = root.Q("table");
            table.AddToClassList("table--phone");

            Vector2 panelSize = root.layout.size;
            if (!(panelSize.x > 0 && panelSize.y > 0 && screenSize.x > 0 && screenSize.y > 0))
                return; // Not laid out yet.

            Vector2 scale = panelSize / screenSize;
            table.style.paddingLeft = safeArea.xMin * scale.x;
            table.style.paddingRight = (screenSize.x - safeArea.xMax) * scale.x;
            table.style.paddingTop = (screenSize.y - safeArea.yMax) * scale.y;
            table.style.paddingBottom = safeArea.yMin * scale.y;
        }
    }
}
