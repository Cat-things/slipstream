using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrictionModKit.SelfTest
{
    /// <summary>Main menu label, menu songs and map border.</summary>
    public partial class SelfTestPlugin
    {
        private static readonly string ExtrasFlag = Path.Combine(Paths.BepInExRootPath, "selftest-extras.flag");

        private static AudioSource Songs() => GameObject.Find("ModPack Songs")?.GetComponent<AudioSource>();
        private static TextMeshProUGUI Credit() => GameObject.Find("Slipstream Credit")?.GetComponentInChildren<TextMeshProUGUI>();

        private static float Distance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>Pushes the player in one direction and returns the furthest distance from the start.</summary>
        private IEnumerator Push(Vector3 direction, float height, float seconds, System.Action<float> done)
        {
            Vector3 center = _lab;
            float furthest = 0f;
            _rb.position = _player.transform.position = center + Vector3.up * height;
            for (float end = Time.time + seconds; Time.time < end;)
            {
                _rb.velocity = direction * 90f;
                yield return new WaitForFixedUpdate();
                furthest = Mathf.Max(furthest, Distance(_rb.position, center));
            }
            _rb.velocity = Vector3.zero;
            done(furthest);
        }

        private IEnumerator RunExtras()
        {
            // Main menu label
            var credit = Credit();
            Check("menu shows the modded label", credit != null && credit.GetParsedText() == "modded with Slipstream", credit == null ? "missing" : credit.text);
            if (credit != null)
            {
                var corners = new Vector3[4];
                credit.rectTransform.GetWorldCorners(corners);
                Check("label is at the bottom right", corners[2].x > Screen.width * 0.9f && corners[2].x <= Screen.width
                    && corners[0].y >= 0 && corners[0].y < Screen.height * 0.1f, corners[0] + " " + corners[2]);
                Color32 first = credit.textInfo.meshInfo[0].colors32[0], last = credit.textInfo.meshInfo[0].colors32[80];
                yield return Wait(0.4f);
                Color32 later = credit.textInfo.meshInfo[0].colors32[0];
                Check("label is a moving rainbow", !first.Equals(last) && !first.Equals(later), first + " " + last + " " + later);
            }

            // Menu songs
            Set("MenuSongs", true); Set("MenuSongsVolume", 0.3f);
            yield return Wait(3f);
            var songs = Songs();
            Check("a song plays in the menu", songs != null && songs.isPlaying && songs.volume > 0.05f && songs.clip.length > 20f,
                (songs == null || songs.clip == null ? "missing" : songs.clip.name + " " + songs.clip.length)
                + ", focused " + Application.isFocused + ", runs in background " + Application.runInBackground);
            if (songs != null && songs.clip != null)
            {
                var skip = AccessTools.Method(AccessTools.TypeByName("FrictionModPack.MenuSongs"), "Skip");
                int count = Directory.GetFiles(Path.Combine(Paths.BepInExRootPath, "songs")).Length;
                var names = new System.Collections.Generic.HashSet<string>();
                var data = new float[2048];
                string report = "";
                bool audible = true;
                for (int i = 0; i < count; i++)
                {
                    float peak = 0f, position = songs.time;
                    for (float end = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < end;)
                    {
                        AudioListener.GetOutputData(data, 0);
                        peak = Mathf.Max(peak, data.Max(v => Mathf.Abs(v)));
                        yield return null;
                    }
                    names.Add(songs.clip.name);
                    audible &= peak > 0.01f && songs.time > position;
                    report += songs.clip.name + " " + peak + " at " + position + "-" + songs.time + "; ";
                    skip.Invoke(null, new object[] { 1 });
                    yield return Wait(1.5f);
                }
                Check("every song is audible", audible, report);
                Check("next goes through every song", names.Count == count, names.Count + " of " + count);
                int stock = MenuManager.audiovol;
                MenuManager.audiovol = 0; yield return Wait(0.2f);
                Check("the game's mute button mutes songs", songs.mute);
                MenuManager.audiovol = stock;
                Set("MenuSongs", false); yield return Wait(1.5f);
                Check("songs stop when turned off", !songs.isPlaying);
                Set("MenuSongs", true); yield return Wait(1f);
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(Paths.BepInExRootPath, "selftest-mainmenu.png"));
            yield return Wait(0.4f);

            FindObjectOfType<MenuManager>().practice();
            yield return WaitForScene("Practice");
            Check("songs stop in a match", Songs() == null || !Songs().isPlaying);
            Check("label is only in the main menu", Credit() == null);

            _player = FindObjectOfType<MovementOFFLINE>();
            _rb = _player.GetComponent<Rigidbody>();
            _lab = _player.transform.position;
            float free = 0f, kept = 0f;
            Set("MapBorder", false);
            yield return Push(Vector3.right, 90f, 1.6f, d => free = d);
            Set("MapBorder", true);
            yield return Push(Vector3.right, 90f, 1.6f, d => kept = d);
            Check("border stops the player past the mountains", free > 120f && kept > 60f && kept < 100f, "off " + free + ", on " + kept);
            float worst = 0f;
            for (int i = 0; i < 8; i++)
            {
                float reached = 0f;
                yield return Push(Quaternion.Euler(0, i * 45f + 10f, 0) * Vector3.forward, 90f, 2.6f, d => reached = d);
                worst = Mathf.Max(worst, reached);
            }
            Check("border holds in every direction", worst < 190f, "furthest " + worst);

            // The parkour section sits about 100 m from the start and must stay reachable.
            var parkour = FindObjectsOfType<BoxCollider>().Where(b => b.bounds.size.magnitude < 20f && Distance(b.transform.position, _lab) < 130f)
                .OrderByDescending(b => Distance(b.transform.position, _lab)).First();
            Vector3 spot = parkour.bounds.center + Vector3.up * (parkour.bounds.extents.y + 1.5f);
            _rb.position = _player.transform.position = spot; _rb.velocity = Vector3.zero;
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            Check("border leaves the far platforms reachable", Distance(_rb.position, spot) < 0.5f, parkour.name + " " + Distance(spot, _lab));

            // Ending up under a mountain
            _rb.position = _player.transform.position = _lab + Vector3.up; _rb.velocity = Vector3.zero;
            yield return Wait(0.8f);
            Vector3 under = _lab + new Vector3(70, 0, 0);
            _rb.position = _player.transform.position = new Vector3(under.x, -3f, under.z);
            yield return Wait(0.4f);
            Check("falling under the map brings the player back", Distance(_rb.position, _lab) < 3f && _rb.position.y > -1f, _rb.position.ToString());
            Check("border still earns XP", GiveXp() == 1);

            SceneManager.LoadScene("Menu");
            yield return WaitForScene("Menu");
            Check("label returns with the menu", Credit() != null);
            FindObjectOfType<MenuManager>().goPlay();
            FindObjectOfType<MenuManager>().goPlayLocal();
            yield return Wait(0.3f);
            FindObjectOfType<MenuManager>().playGameLocal();
            float limit = Time.realtimeSinceStartup + 10f;
            while (FindObjectOfType<MovementOFFLINE>() == null && Time.realtimeSinceStartup < limit) yield return null;
            yield return Wait(1f);
            _player = FindObjectOfType<MovementOFFLINE>();
            _rb = _player.GetComponent<Rigidbody>();
            _lab = new Vector3(5.6f, 0f, 3.9f);
            float arena = 0f;
            for (int i = 0; i < 4; i++)
            {
                float reached = 0f;
                yield return Push(Quaternion.Euler(0, i * 90f + 20f, 0) * Vector3.forward, 45f, 0.8f, d => reached = d);
                arena = Mathf.Max(arena, reached);
            }
            Check("arena wall cannot be jumped over", arena > 18f && arena < 23.5f, SceneManager.GetActiveScene().name + " " + arena);

            var errors = _logs.Where(l => l.Contains("Exception") && l.Contains("FrictionMod")).ToList();
            Check("no errors from the extras", errors.Count == 0, errors.FirstOrDefault() ?? "");
            foreach (var kv in _saved) kv.Key.BoxedValue = kv.Value;
            File.AppendAllText(Results, "DONE\n");
            Application.Quit();
        }
    }
}
