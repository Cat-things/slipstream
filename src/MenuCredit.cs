using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FrictionModKit
{
    /// <summary>Animated rainbow "modded with ..." label at the bottom right of the main menu.</summary>
    internal class MenuCredit : MonoBehaviour
    {
        private TextMeshProUGUI _text;

        public static void Install()
        {
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                var menu = scene.name == "Menu" ? FindObjectOfType<MenuManager>() : null;
                if (menu != null) Create(menu.rankDisplayText.font);
            };
        }

        private static void Create(TMP_FontAsset font)
        {
            var root = new GameObject("Slipstream Credit");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var holder = new GameObject("Text");
            holder.transform.SetParent(root.transform, false);
            var text = holder.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.text = "modded with " + Plugin.Name;
            text.fontSize = 32;
            text.alignment = TextAlignmentOptions.BottomRight;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
            rect.anchoredPosition = new Vector2(-24, 16);
            rect.sizeDelta = new Vector2(600, 50);
            root.AddComponent<MenuCredit>()._text = text;
        }

        private void LateUpdate()
        {
            _text.ForceMeshUpdate();
            var info = _text.textInfo;
            float time = Time.unscaledTime;
            for (int i = 0; i < info.characterCount; i++)
            {
                var character = info.characterInfo[i];
                if (!character.isVisible) continue;
                var mesh = info.meshInfo[character.materialReferenceIndex];
                Color32 color = Color.HSVToRGB(Mathf.Repeat(time * 0.35f - i * 0.04f, 1f), 0.7f, 1f);
                Vector3 bob = Vector3.up * Mathf.Sin(time * 3f - i * 0.4f) * 3f;
                for (int v = character.vertexIndex; v < character.vertexIndex + 4; v++)
                {
                    mesh.colors32[v] = color;
                    mesh.vertices[v] += bob;
                }
            }
            _text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32 | TMP_VertexDataUpdateFlags.Vertices);
        }
    }
}
