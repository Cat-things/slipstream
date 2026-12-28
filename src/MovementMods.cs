using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace FrictionModKit
{
    /// <summary>Multipliers applied to the offline player only. 1 is the stock game.</summary>
    internal static class MovementMods
    {
        private static readonly List<(string Label, ConfigEntry<float> Entry, float Min, float Max)> Sliders =
            new List<(string, ConfigEntry<float>, float, float)>();

        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<float> _speed, _jump, _gravity, _airControl, _dashPower, _dashCooldown, _friction;

        public static bool IsModified =>
            _enabled.Value && Sliders.Any(s => !Mathf.Approximately(s.Entry.Value, 1f));

        public static void Bind(ConfigFile config)
        {
            _enabled = config.Bind("Movement", "Enabled", true, "Apply the offline movement multipliers.");
            _speed = Slider(config, "Speed", "Speed", 0.25f, 4f);
            _jump = Slider(config, "Jump", "Jump", 0.25f, 4f);
            _gravity = Slider(config, "Gravity", "Gravity", 0f, 3f);
            _airControl = Slider(config, "AirControl", "Air control", 0f, 4f);
            _dashPower = Slider(config, "DashPower", "Dash power", 0.25f, 4f);
            _dashCooldown = Slider(config, "DashCooldown", "Dash cooldown", 0f, 3f);
            _friction = Slider(config, "Friction", "Turn friction", 0f, 4f);
        }

        private static ConfigEntry<float> Slider(ConfigFile config, string key, string label, float min, float max)
        {
            var entry = config.Bind("Movement", key, 1f,
                new ConfigDescription(label + " multiplier.", new AcceptableValueRange<float>(min, max)));
            Sliders.Add((label, entry, min, max));
            return entry;
        }

        public static void Draw()
        {
            _enabled.Value = GUILayout.Toggle(_enabled.Value, " Enabled");
            GUI.enabled = _enabled.Value;
            foreach (var s in Sliders)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(s.Label, GUILayout.Width(110));
                float value = GUILayout.HorizontalSlider(s.Entry.Value, s.Min, s.Max, GUILayout.ExpandWidth(true));
                if (GUI.changed) s.Entry.Value = Mathf.Round(value * 20f) / 20f;
                GUI.changed = false;
                GUILayout.Label(s.Entry.Value.ToString("0.00") + "x", GUILayout.Width(45));
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("Reset to stock"))
                foreach (var s in Sliders) s.Entry.Value = 1f;
            GUI.enabled = true;
        }

        private class Stock
        {
            public float Speed, Jump, Gravity, AirControl, DashPower, DashCooldown, Friction;
        }

        private static readonly ConditionalWeakTable<MovementOFFLINE, Stock> StockValues =
            new ConditionalWeakTable<MovementOFFLINE, Stock>();

        // The game copies these into the public fields every frame, so the private copies are what must change.
        private static readonly AccessTools.FieldRef<MovementOFFLINE, float>
            BaseSpeed = AccessTools.FieldRefAccess<MovementOFFLINE, float>("defmaxspeed"),
            BaseGravity = AccessTools.FieldRefAccess<MovementOFFLINE, float>("df"),
            BaseFriction = AccessTools.FieldRefAccess<MovementOFFLINE, float>("defFrictionWeight");

        public static void Apply(MovementOFFLINE player)
        {
            var stock = StockValues.GetValue(player, p => new Stock
            {
                Speed = BaseSpeed(p), Jump = p.jumpHeight, Gravity = BaseGravity(p), AirControl = p.airControl,
                DashPower = p.dashForce, DashCooldown = p.dashCooldown, Friction = BaseFriction(p)
            });
            bool on = IsModified && !PhotonNetwork.InRoom;
            if (on) ScoreGuard.MarkModded();
            float Scale(float value, ConfigEntry<float> by) => on ? value * by.Value : value;

            BaseSpeed(player) = Scale(stock.Speed, _speed);
            player.jumpHeight = Scale(stock.Jump, _jump);
            BaseGravity(player) = Scale(stock.Gravity, _gravity);
            player.airControl = Scale(stock.AirControl, _airControl);
            player.dashForce = Scale(stock.DashPower, _dashPower);
            player.dashCooldown = Scale(stock.DashCooldown, _dashCooldown);
            BaseFriction(player) = Scale(stock.Friction, _friction);
        }
    }

    [HarmonyPatch(typeof(MovementOFFLINE), "Update")]
    internal static class OfflinePlayerPatch
    {
        private static void Prefix(MovementOFFLINE __instance)
        {
            ModMenu.SwallowClicks();
            MovementMods.Apply(__instance);
        }
    }
}
