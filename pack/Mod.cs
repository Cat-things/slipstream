using System.Collections.Generic;
using BepInEx.Configuration;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FrictionModPack
{
    /// <summary>One toggleable mod. Start and Stop bracket the time it is attached to a player.</summary>
    internal abstract class Mod
    {
        private static GUIStyle _keyStyle;
        public ConfigEntry<bool> On;
        public MovementOFFLINE Player;
        protected Rigidbody Body;
        private readonly List<(string Label, ConfigEntry<float> Entry, float Min, float Max)> _options =
            new List<(string, ConfigEntry<float>, float, float)>();
        private ConfigEntry<KeyCode>[] _keys = new ConfigEntry<KeyCode>[0];

        protected abstract string Title { get; }
        /// <summary>Gameplay mods stop the match from earning XP.</summary>
        public virtual bool Gameplay => true;
        protected virtual bool OnByDefault => false;
        /// <summary>True while the mod moves the player itself.</summary>
        public virtual bool OwnsPhysics => false;

        protected string Id => GetType().Name;
        protected Transform Camera => Player.targetCamera;

        public void Bind(ConfigFile config)
        {
            On = config.Bind("Mods", Id, OnByDefault, Title);
            Options(config);
        }

        protected virtual void Options(ConfigFile config) { }

        protected ConfigEntry<float> Option(ConfigFile config, string name, string label, float value, float min, float max)
        {
            var entry = config.Bind("Options", Id + name, value, new ConfigDescription(label, new AcceptableValueRange<float>(min, max)));
            _options.Add((label, entry, min, max));
            return entry;
        }

        protected ConfigEntry<KeyCode> Key(ConfigFile config, string name, KeyCode key)
        {
            var entry = config.Bind("Keys", Id + name, key);
            _keys = _keys.AddToArray(entry);
            return entry;
        }

        public void Start(MovementOFFLINE player)
        {
            if (Player is object) Stop();
            Player = player;
            Body = player.GetComponent<Rigidbody>();
            Enter();
        }

        public void Stop()
        {
            Exit();
            Player = null;
            Body = null;
        }

        protected virtual void Enter() { }
        /// <summary>Undo everything. The player may already be destroyed.</summary>
        protected virtual void Exit() { }
        public virtual void Tick() { }
        public virtual void FixedTick() { }
        public virtual void Collided(Collision collision) { }
        public virtual void Hud() { }

        public void Draw()
        {
            GUILayout.BeginHorizontal();
            On.Value = GUILayout.Toggle(On.Value, " " + Title);
            GUILayout.FlexibleSpace();
            GUILayout.Label(string.Join(" / ", System.Array.ConvertAll(_keys, k => Keys.Label(k.Value))),
                _keyStyle ?? (_keyStyle = new GUIStyle(GUI.skin.label) { wordWrap = false }), GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            if (!On.Value) return;
            foreach (var o in _options)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(24);
                GUILayout.Label(o.Label, GUILayout.Width(100));
                float value = GUILayout.HorizontalSlider(o.Entry.Value, o.Min, o.Max);
                if (!Mathf.Approximately(value, o.Entry.Value)) o.Entry.Value = Mathf.Round(value * 20f) / 20f;
                GUILayout.Label(o.Entry.Value.ToString("0.##"), GUILayout.Width(40));
                GUILayout.EndHorizontal();
            }
        }

        protected void Teleport(Vector3 position, Vector3 velocity = default)
        {
            Body.position = Player.transform.position = position;
            Body.velocity = velocity;
        }
    }

    /// <summary>Keyboard access that ignores keys typed into text fields. Tests can simulate keys.</summary>
    internal static class Keys
    {
        public static readonly HashSet<KeyCode> SimulatedDown = new HashSet<KeyCode>(), SimulatedHeld = new HashSet<KeyCode>();

        // US letters in scan code order; each row starts at the given scan code.
        private static readonly (string Letters, uint Scan)[] Rows = { ("QWERTYUIOP", 0x10), ("ASDFGHJKL", 0x1E), ("ZXCVBNM", 0x2C) };

        [DllImport("user32.dll")] private static extern uint MapVirtualKeyEx(uint code, uint type, System.IntPtr layout);
        [DllImport("user32.dll")] private static extern System.IntPtr GetKeyboardLayout(uint thread);

        /// <summary>
        /// The game reads keys by position on a US keyboard, so KeyCode.Q is the key marked A on AZERTY.
        /// Returns what is printed on the player's own key.
        /// </summary>
        public static string Label(KeyCode key)
        {
            string name = key.ToString();
            if (name.Length != 1) return name;
            foreach (var row in Rows)
            {
                int index = row.Letters.IndexOf(name[0]);
                if (index < 0) continue;
                uint virtualKey = MapVirtualKeyEx(row.Scan + (uint)index, 1, GetKeyboardLayout(0));
                return virtualKey >= 'A' && virtualKey <= 'Z' ? ((char)virtualKey).ToString() : name;
            }
            return name;
        }

        private static bool Typing => EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null;

        public static bool Down(KeyCode key) => SimulatedDown.Remove(key) || (!Typing && Input.GetKeyDown(key));
        public static bool Held(KeyCode key) => SimulatedHeld.Contains(key) || (!Typing && Input.GetKey(key));
    }

    /// <summary>
    /// The game brakes hard in the air, which kills any launch within a few frames.
    /// Flight suspends that until the player lands or the time runs out.
    /// </summary>
    internal static class Flight
    {
        public static readonly AccessTools.FieldRef<MovementOFFLINE, bool> Grounded =
            AccessTools.FieldRefAccess<MovementOFFLINE, bool>("isGrounded");
        public static readonly AccessTools.FieldRef<MovementOFFLINE, bool> Mantling =
            AccessTools.FieldRefAccess<MovementOFFLINE, bool>("isMantling");
        public static readonly AccessTools.FieldRef<MovementOFFLINE, float> LastMantle =
            AccessTools.FieldRefAccess<MovementOFFLINE, float>("lastMantleTime");
        public static readonly AccessTools.FieldRef<MovementOFFLINE, float> Coyote =
            AccessTools.FieldRefAccess<MovementOFFLINE, float>("coyoteTimer");

        private static float _started, _until;

        public static void Launch(float seconds)
        {
            _started = Time.time;
            _until = Time.time + seconds;
        }

        public static bool Tick(MovementOFFLINE player)
        {
            if (Time.time >= _until || Mantling(player)) return false;
            if (Grounded(player) && Time.time > _started + 0.1f)
            {
                _until = 0f;
                return false;
            }
            player.GetComponent<Rigidbody>().AddForce(Vector3.down * player.downForce, ForceMode.Acceleration);
            return true;
        }
    }

    internal static class Visuals
    {
        private static Material _line;

        public static Material LineMaterial => _line != null ? _line : _line = new Material(Shader.Find("Sprites/Default"));

        public static LineRenderer Line(string name, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = LineMaterial;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.numCapVertices = 4;
            return line;
        }

        public static Color Hue(float speed) => Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * speed, 1f), 0.75f, 1f);
    }
}
