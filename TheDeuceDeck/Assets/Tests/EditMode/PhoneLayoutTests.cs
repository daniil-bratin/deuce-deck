using NUnit.Framework;
using TheDeucesDeck.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.Tests.EditMode
{
    public class PhoneLayoutTests
    {
        [Test]
        public void BeforeTheFirstLayout_OnlyTheSizesChange()
        {
            VisualElement root = AssetDatabase
                .LoadAssetAtPath<VisualTreeAsset>("Assets/UI/GameTable.uxml").CloneTree();
            VisualElement table = root.Q("table");

            PhoneLayout.Apply(root, new Rect(10, 5, 80, 45), new Vector2(100, 50));

            Assert.That(table.ClassListContains("table--phone"), Is.True);
            Assert.That(table.style.paddingLeft.keyword, Is.EqualTo(StyleKeyword.Null));
        }

        [Test]
        public void Project_BuildsForPhonesInLandscapeOnly()
        {
            Assert.That(PlayerSettings.allowedAutorotateToPortrait, Is.False);
            Assert.That(PlayerSettings.allowedAutorotateToPortraitUpsideDown, Is.False);
            Assert.That(PlayerSettings.allowedAutorotateToLandscapeLeft, Is.True);
            Assert.That(PlayerSettings.allowedAutorotateToLandscapeRight, Is.True);
        }
    }
}
