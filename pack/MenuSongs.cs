using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace FrictionModPack
{
    /// <summary>Plays the audio files from BepInEx/songs in the main menu, in random order.</summary>
    internal class MenuSongs : MonoBehaviour
    {
        private const float FadeSeconds = 0.6f;
        private static readonly string Folder = Path.Combine(Paths.BepInExRootPath, "songs");
        private static readonly Dictionary<string, AudioType> Types = new Dictionary<string, AudioType>(StringComparer.OrdinalIgnoreCase)
        {
            { ".mp3", AudioType.MPEG }, { ".ogg", AudioType.OGGVORBIS }, { ".wav", AudioType.WAV }
        };
        private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("Menu songs");

        private static MenuSongs _instance;
        private static ConfigEntry<bool> _on;
        private static ConfigEntry<float> _volume;

        private readonly List<string> _files = new List<string>();
        private AudioSource _source;
        private int _index;
        private bool _loading, _wasActive;

        public static void Install(ConfigFile config)
        {
            _on = config.Bind("Songs", "MenuSongs", true, "Play songs in the main menu.");
            _volume = config.Bind("Songs", "MenuSongsVolume", 0.35f, new ConfigDescription("Volume", new AcceptableValueRange<float>(0f, 1f)));
            Directory.CreateDirectory(Folder);
            var host = new GameObject("ModPack Songs");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<MenuSongs>();
            _instance._source = host.AddComponent<AudioSource>();
            _instance._source.playOnAwake = false;
            _instance._source.volume = 0f;
        }

        private void Update()
        {
            bool active = _on.Value && SceneManager.GetActiveScene().name == "Menu";
            if (active && !_wasActive) Scan();
            _wasActive = active;

            float target = active ? _volume.Value : 0f;
            _source.volume = Mathf.MoveTowards(_source.volume, target, Mathf.Max(_volume.Value, 0.05f) * Time.unscaledDeltaTime / FadeSeconds);
            // The game only applies its mute button on the next scene load.
            _source.mute = MenuManager.audiovol == 0;
            if (!active)
            {
                if (_source.isPlaying && _source.volume <= 0f) _source.Stop();
            }
            else if (!_source.isPlaying && !_loading && _files.Count > 0) Skip(1);
        }

        private void Scan()
        {
            string current = _files.ElementAtOrDefault(_index);
            _files.Clear();
            _files.AddRange(Directory.GetFiles(Folder).Where(f => Types.ContainsKey(Path.GetExtension(f))).OrderBy(f => UnityEngine.Random.value));
            _index = Mathf.Max(0, _files.IndexOf(current));
        }

        public static void Skip(int step)
        {
            var player = _instance;
            if (player._loading || player._files.Count == 0) return;
            player._index = (player._index + step + player._files.Count) % player._files.Count;
            player.StartCoroutine(player.Play(player._files[player._index]));
        }

        private IEnumerator Play(string file)
        {
            _loading = true;
            using (var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, Types[Path.GetExtension(file)]))
            {
                yield return request.SendWebRequest();
                var clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
                if (clip == null || clip.length <= 0f)
                {
                    Log.LogWarning("Could not play " + Path.GetFileName(file) + ": " + request.error);
                    _files.Remove(file);
                }
                else
                {
                    var previous = _source.clip;
                    clip.name = Path.GetFileNameWithoutExtension(file);
                    _source.clip = clip;
                    if (_wasActive) _source.Play();
                    if (previous != null) Destroy(previous);
                }
            }
            _loading = false;
        }

        public static void Draw()
        {
            _on.Value = GUILayout.Toggle(_on.Value, " Songs in the main menu");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Volume", GUILayout.Width(100));
            _volume.Value = GUILayout.HorizontalSlider(_volume.Value, 0f, 1f);
            GUILayout.Label(Mathf.RoundToInt(_volume.Value * 100) + "%", GUILayout.Width(40));
            GUILayout.EndHorizontal();
            var player = _instance;
            GUILayout.Label(player._source.isPlaying ? "Playing: " + player._source.clip.name
                : player._wasActive && player._files.Count == 0 ? "No songs in the folder" : "Not playing");
            GUILayout.BeginHorizontal();
            GUI.enabled = player._wasActive;
            if (GUILayout.Button("Previous")) Skip(-1);
            if (GUILayout.Button("Next")) Skip(1);
            GUI.enabled = true;
            if (GUILayout.Button("Open songs folder")) Application.OpenURL(new Uri(Folder).AbsoluteUri);
            GUILayout.EndHorizontal();
            GUILayout.Label("Drop your own mp3, ogg or wav files in the folder. They load the next time the main menu opens.");
        }
    }
}
