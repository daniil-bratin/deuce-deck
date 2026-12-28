using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>A row whose items overlap when they would not otherwise fit.</summary>
    [UxmlElement]
    public partial class CardStrip : VisualElement
    {
        private const float Gap = 10;

        // Measured widths are rounded to whole screen pixels, depending on where
        // the item is. Following that would move the items again without end.
        private const float RoundingTolerance = 5;

        private float _itemSize;

        public CardStrip()
        {
            AddToClassList("card-strip");
            RegisterCallback<GeometryChangedEvent>(_ => Arrange());
        }

        public void AddItem(VisualElement item)
        {
            item.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            Add(item);
        }

        private void Arrange()
        {
            if (childCount < 2)
                return;

            float available = contentRect.width;
            float measured = this[0].layout.width;
            if (float.IsNaN(available) || float.IsNaN(measured) || measured <= 0)
                return;
            if (Mathf.Abs(measured - _itemSize) > RoundingTolerance)
                _itemSize = measured;

            float spacing = Mathf.Min(Gap, (available - _itemSize) / (childCount - 1) - _itemSize);
            for (int i = 1; i < childCount; i++)
                this[i].style.marginLeft = spacing;
        }
    }
}
