using HarmonyLib;
using Photon.Pun;
using Steamworks;
using UnityEngine;

namespace FrictionModKit
{
    /// <summary>
    /// Keeps modded play out of the public leaderboard. Modded matches earn no XP or
    /// achievements, because XP is saved and would be uploaded by a later session.
    /// Online matches are never modded and are left alone.
    /// </summary>
    public static class ScoreGuard
    {
        private static bool _matchModded;
        private static float _lastMarked = float.NegativeInfinity;

        public static bool SessionModded { get; private set; }

        /// <summary>True when the current offline match must not earn progress.</summary>
        public static bool BlockProgress => _matchModded && !PhotonNetwork.InRoom;

        /// <summary>True when scores must not be uploaded.</summary>
        public static bool BlockUploads => SessionModded || MovementMods.IsModified;

        internal static string Status =>
            PhotonNetwork.InRoom ? "Online: gameplay mods are off."
            : BlockProgress ? "Modded match: no XP, achievements or score uploads."
            : BlockUploads ? "Score uploads are off for now."
            : "Stock: scores and XP count as normal.";

        /// <summary>Call from any mod that changes offline gameplay.</summary>
        public static void MarkModded()
        {
            if (PhotonNetwork.InRoom) return;
            _matchModded = true;
            SessionModded = true;
            _lastMarked = Time.unscaledTime;
        }

        /// <summary>True while a mod is changing gameplay. Mods call <see cref="MarkModded"/> every frame.</summary>
        internal static bool ModsActive => MovementMods.IsModified || Time.unscaledTime - _lastMarked < 0.5f;

        /// <summary>Turns XP, achievements and score uploads back on. Does nothing while gameplay mods are active.</summary>
        internal static bool Resume()
        {
            if (ModsActive) return false;
            _matchModded = false;
            SessionModded = false;
            return true;
        }

        internal static void Draw()
        {
            GUILayout.Label(Status);
            if (!BlockProgress && !BlockUploads) return;
            GUI.enabled = !ModsActive;
            if (GUILayout.Button(ModsActive ? "Turn off gameplay mods to save progress again" : "Save progress again")) Resume();
            GUI.enabled = true;
        }

        internal static void OnMatchStarted() => _matchModded = false;
    }

    [HarmonyPatch(typeof(SteamLeaderboardManager), nameof(SteamLeaderboardManager.UploadScore))]
    internal static class BlockUploadPatch
    {
        private static bool Prefix() => !ScoreGuard.BlockUploads;
    }

    [HarmonyPatch(typeof(rankManager), nameof(rankManager.increaseRank))]
    internal static class BlockXpPatch
    {
        private static bool Prefix() => !ScoreGuard.BlockProgress;
    }

    [HarmonyPatch(typeof(SteamUserStats), nameof(SteamUserStats.SetAchievement))]
    internal static class BlockAchievementPatch
    {
        private static bool Prefix() => !ScoreGuard.BlockProgress;
    }

    [HarmonyPatch(typeof(SteamUserStats), nameof(SteamUserStats.SetStat), typeof(string), typeof(int))]
    internal static class BlockStatPatch
    {
        private static bool Prefix() => !ScoreGuard.BlockProgress;
    }
}
