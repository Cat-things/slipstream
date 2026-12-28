using System.Collections;
using BepInEx;
using BepInEx.Configuration;
using FrictionModKit;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace FrictionModPack
{
    [BepInPlugin("friction.modpack", "Slipstream Mod Pack", "0.2.0")]
    [BepInDependency("friction.modkit", "0.3.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;

        internal static readonly MapBorder Border = new MapBorder();

        internal static readonly Mod[] Mods =
        {
            new WallJump(), new DoubleJump(), new Fly(), new Grapple(), new SlowMotion(), new Rewind(),
            new Checkpoints(), new Bouncy(), new Size(), new BallGun(), new Blast(),
            new Rainbow(), new Trail(), new Speedometer(), new Disco(), Border
        };

        private void Awake()
        {
            Instance = this;
            Config.SaveOnConfigSet = false;
            foreach (var mod in Mods) mod.Bind(Config);
            MenuSongs.Install(Config);
            new Harmony("friction.modpack").PatchAll(typeof(Plugin).Assembly);
            ModMenu.AddSection("Mods", () =>
            {
                foreach (var mod in Mods) mod.Draw();
            });
            ModMenu.AddSection("Songs", MenuSongs.Draw);
        }

        private void Update()
        {
            foreach (var mod in Mods)
                if (mod.Player is object && (mod.Player == null || !mod.On.Value || PhotonNetwork.InRoom)) mod.Stop();
        }

        private void OnGUI()
        {
            foreach (var mod in Mods)
                if (mod.Player != null) mod.Hud();
        }

        private void OnApplicationQuit() => Config.Save();

        internal static void Run(IEnumerator routine) => Instance.StartCoroutine(routine);
    }

    /// <summary>Runs the mods from the first offline player's own update loop.</summary>
    [HarmonyPatch(typeof(MovementOFFLINE))]
    internal static class PlayerPatches
    {
        private static bool Handles(MovementOFFLINE player) => player.playerID == 0 && !PhotonNetwork.InRoom;

        [HarmonyPatch("Update"), HarmonyPostfix]
        private static void AfterUpdate(MovementOFFLINE __instance)
        {
            if (!Handles(__instance) || __instance.targetCamera == null) return;
            foreach (var mod in Plugin.Mods)
            {
                if (!mod.On.Value) continue;
                if (mod.Player != __instance) mod.Start(__instance);
                if (mod.Gameplay) ScoreGuard.MarkModded();
                mod.Tick();
            }
        }

        [HarmonyPatch("FixedUpdate"), HarmonyPrefix]
        private static bool BeforeFixedUpdate(MovementOFFLINE __instance)
        {
            if (!Handles(__instance)) return true;
            bool owned = false;
            foreach (var mod in Plugin.Mods)
            {
                if (mod.Player != __instance) continue;
                mod.FixedTick();
                owned |= mod.OwnsPhysics;
            }
            return !owned && !Flight.Tick(__instance);
        }

        [HarmonyPatch("FixedUpdate"), HarmonyPostfix]
        private static void AfterFixedUpdate(MovementOFFLINE __instance)
        {
            if (!PhotonNetwork.InRoom) Plugin.Border.Contain(__instance);
        }

        [HarmonyPatch("OnCollisionEnter"), HarmonyPostfix]
        private static void AfterCollision(MovementOFFLINE __instance, Collision collision)
        {
            foreach (var mod in Plugin.Mods)
                if (mod.Player == __instance) mod.Collided(collision);
        }
    }
}
