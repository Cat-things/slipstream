using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FrictionModKit.SelfTest
{
    public partial class SelfTestPlugin
    {
        private static readonly string PackFlag = Path.Combine(Paths.BepInExRootPath, "selftest-pack.flag");
        private static readonly string[] Cosmetic = { "Rainbow", "Trail", "Speedometer", "Disco" };
        private static readonly string[] Gameplay = { "DoubleJump", "WallJump", "Fly", "Grapple", "SlowMotion", "Rewind",
            "Checkpoints", "Bouncy", "Size", "BallGun", "Blast" };

        private MovementOFFLINE _player;
        private Rigidbody _rb;
        private Vector3 _lab;
        private int _layer;

        private static void Key(KeyCode key, string set, bool on)
        {
            var type = AccessTools.TypeByName("FrictionModPack.Keys");
            if (type == null) return;
            var keys = (HashSet<KeyCode>)AccessTools.Field(type, set).GetValue(null);
            if (on) keys.Add(key); else keys.Remove(key);
        }

        private static void Tap(KeyCode key) => Key(key, "SimulatedDown", true);
        private static void Hold(KeyCode key, bool on) => Key(key, "SimulatedHeld", on);
        private static WaitForSecondsRealtime Wait(float s) => new WaitForSecondsRealtime(s);

        private GameObject Box(Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.position = position;
            box.transform.localScale = size;
            box.layer = _layer;
            return box;
        }

        private void Place(Vector3 offset, Vector3 velocity = default)
        {
            _rb.position = _player.transform.position = _lab + offset;
            _rb.velocity = velocity;
        }

        private IEnumerator BuildLab()
        {
            _player = FindObjectOfType<MovementOFFLINE>();
            _rb = _player.GetComponent<Rigidbody>();
            _layer = Enumerable.Range(0, 32).First(i => (_player.groundLayer.value & (1 << i)) != 0);
            _lab = _player.transform.position + Vector3.up * 80f;
            Box(_lab + Vector3.down * 0.5f, new Vector3(60, 1, 60));
            Place(Vector3.up);
            yield return Wait(0.6f);
        }

        private IEnumerator RunPack()
        {
            FindObjectOfType<MenuManager>().practice();
            yield return WaitForScene("Practice");
            yield return BuildLab();
            Check("lab platform holds the player", Mathf.Abs(_player.transform.position.y - _lab.y) < 1.5f);

            // Cosmetic mods
            var sprite = _player.sr;
            Color stock = sprite.color;
            Set("Rainbow", true); yield return Wait(0.2f);
            Color first = sprite.color; yield return Wait(0.3f);
            bool cycles = first != sprite.color;
            Set("Rainbow", false); yield return Wait(0.1f);
            Check("rainbow cycles and restores", cycles && sprite.color == stock);

            Set("Trail", true); yield return Wait(0.2f);
            bool trail = _player.GetComponentInChildren<TrailRenderer>() != null;
            Set("Trail", false); yield return Wait(0.1f);
            Check("trail appears and is removed", trail && _player.GetComponentInChildren<TrailRenderer>() == null);

            Set("Speedometer", true); Place(Vector3.up * 5, Vector3.right * 20); yield return Wait(0.1f);
            var hud = AccessTools.TypeByName("FrictionModPack.Speedometer");
            float shown = hud == null ? -1 : (float)AccessTools.Field(hud, "Top").GetValue(null);
            Check("speedometer reads speed", shown > 10f && shown < 40f, "top " + shown);
            Set("Speedometer", false);

            var sun = FindObjectsOfType<Light>().FirstOrDefault(l => l.type == LightType.Directional);
            Color sunStock = sun.color;
            Set("Disco", true); yield return Wait(0.3f);
            bool changed = sun.color != sunStock;
            Set("Disco", false); yield return Wait(0.1f);
            Check("disco changes the light and restores it", changed && sun.color == sunStock);
            Check("cosmetic mods still earn XP", GiveXp() == 1);

            // Gameplay mods
            Set("DoubleJump", true); Place(Vector3.up * 20); yield return Wait(0.4f);
            Tap(KeyCode.Space); yield return Wait(0.06f);
            float once = _rb.velocity.y; yield return Wait(0.3f);
            float before = _rb.velocity.y;
            Tap(KeyCode.Space); yield return Wait(0.06f);
            Check("double jump works once per airtime", once > 3f && _rb.velocity.y <= before, once + " then " + _rb.velocity.y);
            Key(KeyCode.Space, "SimulatedDown", false); // the refused tap was never consumed
            Set("DoubleJump", false);
            Check("gameplay mods earn no XP", GiveXp() == 0);

            Set("WallJump", true);
            var wall = Box(_lab + new Vector3(3, 15, 0), new Vector3(1, 30, 20));
            Place(new Vector3(2.05f, 15, 0), Vector3.right * 6); yield return Wait(0.12f);
            Tap(KeyCode.Space);
            // Track the peak: a frame hitch can run many physics steps before the next check.
            Vector3 kick = Vector3.zero;
            for (float stop = Time.time + 0.3f; Time.time < stop;)
            {
                yield return new WaitForFixedUpdate();
                if (_rb.velocity.y > kick.y) kick = _rb.velocity;
            }
            Check("wall jump kicks away and up", kick.x < -6f && kick.y > 6f, kick.ToString());
            Destroy(wall); Set("WallJump", false);

            Set("Fly", true); Place(Vector3.up * 15); yield return Wait(0.1f);
            Tap(KeyCode.V); yield return Wait(0.1f);
            float height = _player.transform.position.y; yield return Wait(0.7f);
            float drift = Mathf.Abs(_player.transform.position.y - height);
            Tap(KeyCode.V); yield return Wait(0.5f);
            Check("fly hovers, then falls when off", drift < 0.3f && _player.transform.position.y < height - 0.5f, "drift " + drift);
            Set("Fly", false);

            Set("Grapple", true); Place(Vector3.up * 12); yield return Wait(0.05f);
            Transform cam = _player.targetCamera;
            Vector3 aim = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            var block = Box(_player.transform.position + aim * 30 + Vector3.up * 5, new Vector3(30, 60, 30));
            yield return new WaitForFixedUpdate();
            float far = Vector3.Dot(_player.transform.position - _lab, aim);
            Hold(KeyCode.E, true); yield return Wait(0.5f);
            float near = Vector3.Dot(_player.transform.position - _lab, aim);
            Check("grapple pulls the player", near - far > 4f, "moved " + (near - far));
            Hold(KeyCode.E, false); Destroy(block); Set("Grapple", false);

            Set("SlowMotion", true); Hold(KeyCode.Q, true); yield return Wait(0.1f);
            float slow = Time.timeScale;
            Hold(KeyCode.Q, false); yield return Wait(0.1f);
            Check("slow motion while held", slow < 0.6f && Mathf.Approximately(Time.timeScale, 1f), "scale " + slow);
            Set("SlowMotion", false);

            Set("Rewind", true); Place(Vector3.up); yield return Wait(0.8f);
            Vector3 start = _player.transform.position;
            Place(new Vector3(15, 1, 0)); yield return Wait(0.5f);
            Hold(KeyCode.R, true); yield return Wait(0.6f); Hold(KeyCode.R, false); yield return Wait(0.05f);
            Check("rewind goes back in time", Vector3.Distance(_player.transform.position, start) < 2f,
                "distance " + Vector3.Distance(_player.transform.position, start));
            Set("Rewind", false);

            Set("Checkpoints", true); Place(Vector3.up); yield return Wait(0.4f);
            start = _player.transform.position;
            Tap(KeyCode.F5); yield return Wait(0.1f);
            Place(new Vector3(0, 1, 18)); yield return Wait(0.1f);
            Tap(KeyCode.F6); yield return Wait(0.1f);
            Check("checkpoint returns the player", Vector3.Distance(_player.transform.position, start) < 1.5f);
            Set("Checkpoints", false);

            Set("Bouncy", true); Place(Vector3.up * 8);
            float up = 0, end = Time.time + 2.5f;
            while (Time.time < end) { up = Mathf.Max(up, _rb.velocity.y); yield return null; }
            Check("bouncy landing bounces", up > 4f, "up " + up);
            Set("Bouncy", false);

            Vector3 scale = _player.transform.localScale;
            Set("Size", true); Set("SizeScale", 3f); yield return Wait(0.2f);
            bool big = Mathf.Approximately(_player.transform.localScale.y, scale.y * 3f);
            Set("Size", false); yield return Wait(0.2f);
            Check("size scales and restores", big && _player.transform.localScale == scale);

            Set("BallGun", true); Place(Vector3.up); yield return Wait(0.3f);
            Tap(KeyCode.B); yield return Wait(0.1f);
            var ball = GameObject.Find("ModPack Ball");
            Check("ball gun fires a ball", ball != null && ball.GetComponent<Rigidbody>().velocity.magnitude > 5f);
            Set("BallGun", false); yield return Wait(0.1f);

            Set("Blast", true);
            var loose = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            loose.transform.position = _player.transform.position + new Vector3(2, 0.3f, 0);
            var looseBody = loose.AddComponent<Rigidbody>(); yield return Wait(0.2f);
            Tap(KeyCode.F); yield return Wait(0.08f);
            Check("blast throws loose objects", looseBody.velocity.magnitude > 3f, looseBody.velocity.ToString());
            Destroy(loose); Set("Blast", false);

            // Everything at once, then again on a real local map
            _logs.Clear();
            foreach (var mod in Cosmetic.Concat(Gameplay)) Set(mod, true);
            Place(Vector3.up);
            for (int i = 0; i < 6; i++) { Tap(KeyCode.B); yield return Wait(0.15f); }
            Tap(KeyCode.F); yield return Wait(0.1f);
            Hold(KeyCode.E, true); yield return Wait(0.1f);
            AccessTools.Field(AccessTools.TypeByName("FrictionModKit.ModMenu"), "_tab")?.SetValue(null, 2);
            SetMenuOpen(true); yield return Wait(0.2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Paths.BepInExRootPath, "selftest-pack.png"));
            yield return Wait(0.4f);
            Hold(KeyCode.E, false); SetMenuOpen(false);

            SceneManager.LoadScene("Menu");
            yield return WaitForScene("Menu");
            // The local lobby screen fills in the player list that the map needs.
            FindObjectOfType<MenuManager>().goPlay();
            FindObjectOfType<MenuManager>().goPlayLocal();
            yield return Wait(0.3f);
            FindObjectOfType<MenuManager>().playGameLocal();
            float limit = Time.realtimeSinceStartup + 10f;
            while (FindObjectOfType<MovementOFFLINE>() == null && Time.realtimeSinceStartup < limit) yield return null;
            yield return Wait(1f);
            var local = FindObjectOfType<MovementOFFLINE>();
            Check("mods start on a local map", local != null && local.GetComponentInChildren<TrailRenderer>() != null,
                SceneManager.GetActiveScene().name);
            Tap(KeyCode.B); Tap(KeyCode.F); yield return Wait(0.4f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Paths.BepInExRootPath, "selftest-local.png"));
            yield return Wait(0.4f);
            var errors = _logs.Where(l => l.Contains("Exception") && l.Contains("FrictionMod")).ToList();
            Check("no errors from the mods", errors.Count == 0, errors.FirstOrDefault() ?? "");

            foreach (var kv in _saved) kv.Key.BoxedValue = kv.Value;
            File.AppendAllText(Results, "DONE\n");
            Application.Quit();
        }
    }
}
