using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrictionModKit
{
    [BepInPlugin(Guid, Name, "0.3.1")]
    public class Plugin : BaseUnityPlugin
    {
        // The id predates the name and stays, because settings and add-ons refer to it.
        public const string Guid = "friction.modkit";
        public const string Name = "Slipstream";

        internal static ConfigEntry<KeyCode> MenuKey;
        internal static ConfigEntry<bool> BoosterFix;

        private void Awake()
        {
            // Sliders change every frame while dragged, so save when the menu closes instead.
            Config.SaveOnConfigSet = false;
            MenuKey = Config.Bind("Menu", "Key", KeyCode.F1, "Opens and closes the mod menu.");
            BoosterFix = Config.Bind("Fixes", "BoosterFix", true,
                "Boosters launch loose objects in offline modes instead of throwing an error.");
            MovementMods.Bind(Config);

            SceneManager.sceneLoaded += (scene, mode) =>
            {
                if (mode == LoadSceneMode.Single) ScoreGuard.OnMatchStarted();
            };
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            MenuCredit.Install();
            ModMenu.AddSection("Movement", MovementMods.Draw);
            ModMenu.AddSection("Fixes", () =>
                BoosterFix.Value = GUILayout.Toggle(BoosterFix.Value, " Boosters launch loose objects (offline)"));
            gameObject.AddComponent<ModMenu>().Closed += Config.Save;
        }

        private void OnApplicationQuit() => Config.Save();
    }
}
