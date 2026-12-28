using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace FrictionModKit
{
    /// <summary>The in-game mod menu. Other plugins can add their own section with <see cref="AddSection"/>.</summary>
    public class ModMenu : MonoBehaviour
    {
        private static readonly List<(string Title, Action Draw)> Sections = new List<(string, Action)>();
        private static Rect _window = new Rect(20, 40, 400, 0);
        private static GUIStyle _windowStyle;
        private static int _tab;
        private static Vector2 _scroll;
        private static float _contentHeight = 100f;
        private bool _wasOpen;
        private CursorLockMode _lockState;
        private bool _cursorVisible;

        internal event Action Closed;

        public static bool IsOpen { get; set; }

        private static float UiScale => Mathf.Max(1f, Screen.height / 1080f * 1.25f);

        /// <summary>Adds a section to the menu. <paramref name="draw"/> runs inside OnGUI and may use GUILayout.</summary>
        public static void AddSection(string title, Action draw) => Sections.Add((title, draw));

        /// <summary>Left click is also dash, so clicks on the menu must not reach the player.</summary>
        internal static void SwallowClicks()
        {
            if (!IsOpen || !(Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))) return;
            var pointer = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / UiScale;
            if (_window.Contains(pointer)) Input.ResetInputAxes();
        }

        private void Update()
        {
            if (Input.GetKeyDown(Plugin.MenuKey.Value)) IsOpen = !IsOpen;
        }

        private void LateUpdate()
        {
            if (IsOpen)
            {
                if (!_wasOpen)
                {
                    _lockState = Cursor.lockState;
                    _cursorVisible = Cursor.visible;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_wasOpen)
            {
                Cursor.lockState = _lockState;
                Cursor.visible = _cursorVisible;
                Closed?.Invoke();
            }
            _wasOpen = IsOpen;
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            if (_windowStyle == null || _windowStyle.normal.background == null)
            {
                var background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                background.SetPixel(0, 0, new Color(0.09f, 0.09f, 0.11f, 0.94f));
                background.Apply();
                _windowStyle = new GUIStyle(GUI.skin.window);
                _windowStyle.normal.background = _windowStyle.onNormal.background = background;
                _windowStyle.border = new RectOffset(0, 0, 0, 0);
            }
            GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
            _window = GUILayout.Window(0x46524B, _window, DrawWindow, Plugin.Name + " (" + Plugin.MenuKey.Value + ")", _windowStyle);
        }

        private static void DrawWindow(int id)
        {
            GUILayout.Space(6);
            int tab = GUILayout.Toolbar(_tab, Sections.Select(x => x.Title).ToArray());
            if (tab != _tab)
            {
                _tab = tab;
                _scroll = Vector2.zero;
                _window.height = 0;
            }
            float height = Mathf.Min(_contentHeight + 8f, Screen.height / UiScale - 215f);
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(height));
            GUILayout.BeginVertical();
            Sections[_tab].Draw();
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                float measured = GUILayoutUtility.GetLastRect().height;
                if (measured < _contentHeight) _window.height = 0;
                _contentHeight = measured;
            }
            GUILayout.EndScrollView();
            ScoreGuard.Draw();
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }
    }

    /// <summary>Stops the camera turning with the mouse while the menu is open.</summary>
    [HarmonyPatch(typeof(ThirdPersonCamera), "LateUpdate")]
    internal static class CameraPatch
    {
        private static void Prefix(ThirdPersonCamera __instance, out float __state)
        {
            __state = __instance.sensitivity;
            if (ModMenu.IsOpen) __instance.sensitivity = 0f;
        }

        private static void Postfix(ThirdPersonCamera __instance, float __state) => __instance.sensitivity = __state;
    }

    [HarmonyPatch(typeof(NewMovement), "Update")]
    internal static class OnlinePlayerClickPatch
    {
        private static void Prefix() => ModMenu.SwallowClicks();
    }
}
