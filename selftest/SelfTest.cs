using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrictionModKit.SelfTest
{
    /// <summary>
    /// Development-only plugin. Drives the real game, writes results to
    /// BepInEx/selftest-results.txt and quits. Talks to the mod kit through its
    /// config and reflection so that it can also run (and fail) without the kit.
    /// </summary>
    [BepInPlugin("friction.modkit.selftest", "Friction Mod Kit Self Test", "1.0.0")]
    public partial class SelfTestPlugin : BaseUnityPlugin
    {
        private const string KitGuid = "friction.modkit";
        private static readonly string Results = Path.Combine(Paths.BepInExRootPath, "selftest-results.txt");
        private readonly List<string> _logs = new List<string>();
        private readonly Dictionary<ConfigEntryBase, object> _saved = new Dictionary<ConfigEntryBase, object>();

        private void Awake()
        {
            File.WriteAllText(Results, "");
            Application.logMessageReceived += (msg, stack, type) => _logs.Add(type + ": " + msg + " " + stack);
            var host = new GameObject("SelfTestHost") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<Runner>().StartCoroutine(Run());
        }

        private class Runner : MonoBehaviour { }

        private static void Check(string name, bool ok, string detail = "") =>
            File.AppendAllText(Results, (ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " [" + detail + "]") + "\n");

        private bool Set(string key, object value)
        {
            var entry = new[] { KitGuid, "friction.modpack" }.Where(Chainloader.PluginInfos.ContainsKey)
                .SelectMany(g => Chainloader.PluginInfos[g].Instance.Config)
                .Where(p => p.Key.Key == key).Select(p => p.Value).FirstOrDefault();
            if (entry == null) return false;
            if (!_saved.ContainsKey(entry)) _saved[entry] = entry.BoxedValue;
            entry.BoxedValue = value;
            return true;
        }

        private static T Field<T>(object o, string name) => (T)AccessTools.Field(o.GetType(), name).GetValue(o);

        private static void SetMenuOpen(bool open) =>
            AccessTools.Property(AccessTools.TypeByName("FrictionModKit.ModMenu"), "IsOpen")?.SetValue(null, open);

        private static IEnumerator WaitForScene(string scene)
        {
            float end = Time.realtimeSinceStartup + 15f;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < end) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
        }

        private bool Uploaded() => _logs.Any(l => l.Contains("Uploading score:") || l.Contains("Queuing score"));

        private static int GiveXp()
        {
            bool before = MenuManager.updateRank;
            var go = new GameObject("xp probe");
            var rm = go.AddComponent<rankManager>();
            rm.enabled = false;
            rm.rk = new GameObject("rk");
            rm.levelUP = new GameObject("lvl");
            try { rm.increaseRank(1); } catch (Exception e) { Debug.Log("xp probe: " + e.Message); }
            int xp = Field<int>(rm, "curRank");
            MenuManager.updateRank = before;
            Destroy(go);
            return xp;
        }

        private IEnumerator Run()
        {
            yield return WaitForScene("Menu");
            // The player's own settings must not affect the run; they are restored at the end.
            foreach (var mod in Cosmetic.Concat(Gameplay)) Set(mod, false);
            foreach (var slider in new[] { "Speed", "Jump", "Gravity" }) Set(slider, 1f);
            Set("Enabled", true);
            if (File.Exists(ExtrasFlag)) { yield return RunExtras(); yield break; }
            if (File.Exists(PackFlag)) { yield return RunPack(); yield break; }
            if (File.Exists(InputFlag)) { yield return ReportInputState(); yield break; }
            Check("kit is loaded", Chainloader.PluginInfos.ContainsKey(KitGuid));
            Check("stock session still uploads the score", Uploaded());

            FindObjectOfType<MenuManager>().practice();
            yield return WaitForScene("Practice");
            var player = FindObjectOfType<MovementOFFLINE>();
            Check("practice scene has an offline player", player != null, SceneManager.GetActiveScene().name);
            Check("stock session still earns XP", GiveXp() == 1);

            yield return BoosterTest();

            float speed = Field<float>(player, "defmaxspeed"), jump = player.jumpHeight, grav = Field<float>(player, "df");
            Set("Speed", 2f); Set("Jump", 1.5f); Set("Gravity", 0.5f);
            yield return null; yield return null; yield return null;
            Check("speed slider doubles speed", Mathf.Approximately(player.maxSpeed, speed * 2f), speed + " -> " + player.maxSpeed);
            Check("jump slider scales jump", Mathf.Approximately(player.jumpHeight, jump * 1.5f), jump + " -> " + player.jumpHeight);
            Check("gravity slider scales gravity", Mathf.Approximately(Field<float>(player, "df"), grav * 0.5f), grav + " -> " + Field<float>(player, "df"));
            Check("modded match earns no XP", GiveXp() == 0);

            SetMenuOpen(true);
            yield return null; yield return null;
            Check("menu frees the cursor", Cursor.lockState == CursorLockMode.None && Cursor.visible, Cursor.lockState.ToString());
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(Paths.BepInExRootPath, "selftest-menu.png"));
            yield return new WaitForSecondsRealtime(0.5f);
            SetMenuOpen(false);
            yield return null; yield return null;
            Check("closing the menu locks the cursor again", Cursor.lockState == CursorLockMode.Locked, Cursor.lockState.ToString());

            var resume = AccessTools.Method(AccessTools.TypeByName("FrictionModKit.ScoreGuard"), "Resume");
            Check("saving cannot resume while mods are on", resume != null && !(bool)resume.Invoke(null, null) && GiveXp() == 0);
            Set("Speed", 1f); Set("Jump", 1f); Set("Gravity", 1f);
            yield return null; yield return null; yield return null;
            Check("resetting sliders restores stock values", Mathf.Approximately(player.maxSpeed, speed)
                && Mathf.Approximately(player.jumpHeight, jump) && Mathf.Approximately(Field<float>(player, "df"), grav));
            Check("same match still earns no XP after reset", GiveXp() == 0);

            _logs.Clear();
            SceneManager.LoadScene("Menu");
            yield return WaitForScene("Menu");
            Check("no score upload after modded play", !Uploaded());
            Check("saving resumes once mods are off", resume != null && (bool)resume.Invoke(null, null) && GiveXp() == 1);

            foreach (var kv in _saved) kv.Key.BoxedValue = kv.Value;
            File.AppendAllText(Results, "DONE\n");
            Application.Quit();
        }

        private static readonly string InputFlag = Path.Combine(Paths.BepInExRootPath, "selftest-input.flag");

        /// <summary>Stays in the practice map and keeps publishing state for run-inputtest.ps1.</summary>
        private IEnumerator ReportInputState()
        {
            FindObjectOfType<MenuManager>().practice();
            yield return WaitForScene("Practice");
            var player = FindObjectOfType<MovementOFFLINE>();
            var camera = FindObjectOfType<ThirdPersonCamera>();
            Vector3 start = player.transform.position;
            var isOpen = AccessTools.Property(AccessTools.TypeByName("FrictionModKit.ModMenu"), "IsOpen");
            var keys = AccessTools.TypeByName("FrictionModPack.Keys");
            // Without a label method the menu shows the raw key name.
            string label = (string)AccessTools.Method(keys, "Label")?.Invoke(null, new object[] { KeyCode.Q }) ?? "Q";
            Set("Speed", 1f);
            foreach (var mod in Cosmetic.Concat(Gameplay)) Set(mod, false);
            while (File.Exists(InputFlag))
            {
                try
                {
                    File.WriteAllText(Results, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0}|{1:0.00}|{2:0.000}|{3:0.00}|{4:0.00}|{5:0.00}|{6}", isOpen.GetValue(null), player.maxSpeed,
                        Field<float>(player, "lastDashTime"), Field<float>(camera, "_rotationX"), Time.timeScale, Vector3.Distance(start, player.transform.position), label));
                }
                catch (IOException) { }
                yield return new WaitForSecondsRealtime(0.05f);
            }
            foreach (var kv in _saved) kv.Key.BoxedValue = kv.Value;
            Application.Quit();
        }

        private IEnumerator BoosterTest()
        {
            var booster = FindObjectsOfType<Booster>().FirstOrDefault(b => b.GetComponent<Collider>() != null);
            if (booster == null) { Check("booster found", false); yield break; }
            _logs.Clear();
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.localScale = Vector3.one * 0.3f;
            Bounds b = booster.GetComponent<Collider>().bounds;
            ball.transform.position = new Vector3(b.center.x, b.max.y + 0.6f, b.center.z);
            var rb = ball.AddComponent<Rigidbody>();
            float best = 0f, end = Time.time + 2f;
            while (Time.time < end) { best = Mathf.Max(best, rb.velocity.y); yield return new WaitForFixedUpdate(); }
            Destroy(ball);
            Check("booster launches loose objects", best > 3f, "max upward speed " + best);
            Check("booster throws no errors", !_logs.Any(l => l.Contains("NullReference")));
        }
    }
}
