using TheDeucesDeck.GameFlow;
using UnityEngine;

namespace TheDeucesDeck.UI
{
    /// <summary>Keeps the chosen rules on the device between launches.</summary>
    public static class SavedRules
    {
        private const string DefaultPrefix = "Rules.";

        /// <param name="prefix">Lets tests keep away from the player's own settings.</param>
        public static GameRules Load(string prefix = DefaultPrefix) => GameRules.Nearest(
            PlayerPrefs.GetInt(prefix + nameof(GameRules.HandSize), GameRules.Default.HandSize),
            PlayerPrefs.GetInt(prefix + nameof(GameRules.DeucedPairs), GameRules.Default.DeucedPairs));

        public static void Save(GameRules rules, string prefix = DefaultPrefix)
        {
            PlayerPrefs.SetInt(prefix + nameof(GameRules.HandSize), rules.HandSize);
            PlayerPrefs.SetInt(prefix + nameof(GameRules.DeucedPairs), rules.DeucedPairs);
            PlayerPrefs.Save(); // Phones may close the app without warning.
        }
    }
}
