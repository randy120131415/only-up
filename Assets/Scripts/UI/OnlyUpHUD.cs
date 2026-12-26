using System;
using UnityEngine;
using UnityEngine.UI;

namespace OnlyUp
{
    public class OnlyUpHUD : MonoBehaviour
    {
        public PlayerCheckpointSystem checkpointSystem;
        public float summitHeight = 2000f;

        private Text _altitudeText;
        private Text _statsText;
        private Text _zoneText;
        private Text _toastText;
        private RectTransform _progressMarker;
        private RectTransform _progressFillRt;

        private float _toastTimer;
        private string _lastZone = "";

        private void Start()
        {
            if (checkpointSystem == null)
            {
                checkpointSystem = FindFirstObjectByType<PlayerCheckpointSystem>();
            }
            if (checkpointSystem != null)
            {
                checkpointSystem.OnStatusMessage += ShowToast;
            }

            BuildCanvas();
        }

        private void OnDestroy()
        {
            if (checkpointSystem != null)
            {
                checkpointSystem.OnStatusMessage -= ShowToast;
            }
        }

        private void Update()
        {
            if (checkpointSystem == null) return;

            float alt = checkpointSystem.CurrentAltitude;
            float peak = checkpointSystem.PeakAltitude;
            float pct = Mathf.Clamp01(alt / summitHeight);
            TimeSpan ts = TimeSpan.FromSeconds(checkpointSystem.ElapsedTime);

            _altitudeText.text = $"{alt:F1} m  /  {summitHeight:F0} m";
            _statsText.text = $"最高 {peak:F1} m   |   計時 {ts.Minutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 100}\n存檔：{checkpointSystem.CheckpointLabel}";

            string zone = AltitudeAtmosphereController.GetZoneName(alt);
            _zoneText.text = zone;
            if (!string.IsNullOrEmpty(_lastZone) && _lastZone != zone)
            {
                ShowToast($"進入 {zone}");
            }
            _lastZone = zone;

            if (_progressFillRt != null)
            {
                _progressFillRt.anchorMax = new Vector2(1f, pct);
            }
            if (_progressMarker != null)
            {
                _progressMarker.anchorMin = new Vector2(0.5f, pct);
                _progressMarker.anchorMax = new Vector2(0.5f, pct);
                _progressMarker.anchoredPosition = Vector2.zero;
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f && _toastText != null)
                {
                    _toastText.text = "";
                }
            }
        }

        public void ShowToast(string message)
        {
            if (_toastText == null) return;
            _toastText.text = message;
            _toastTimer = 4.0f;
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("OnlyUp_HUD_Canvas");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Top-left info panel
            var panel = CreatePanel(canvasGo.transform, "InfoPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -20f), new Vector2(460f, 145f), new Color(0.05f, 0.08f, 0.14f, 0.68f));
            _altitudeText = CreateText(panel.transform, "AltitudeText", font, 34, FontStyle.Bold, Color.white, TextAnchor.UpperLeft, new Vector2(18f, -12f), new Vector2(424f, 44f));
            _zoneText = CreateText(panel.transform, "ZoneText", font, 19, FontStyle.Bold, new Color(0.45f, 0.88f, 1f), TextAnchor.UpperLeft, new Vector2(18f, -58f), new Vector2(424f, 28f));
            _statsText = CreateText(panel.transform, "StatsText", font, 17, FontStyle.Normal, new Color(0.88f, 0.92f, 0.96f), TextAnchor.UpperLeft, new Vector2(18f, -88f), new Vector2(424f, 50f));

            // Top-center toast notification
            var toastGo = new GameObject("ToastText");
            toastGo.transform.SetParent(canvasGo.transform, false);
            var toastRt = toastGo.AddComponent<RectTransform>();
            toastRt.anchorMin = new Vector2(0.5f, 1f);
            toastRt.anchorMax = new Vector2(0.5f, 1f);
            toastRt.pivot = new Vector2(0.5f, 1f);
            toastRt.anchoredPosition = new Vector2(0f, -28f);
            toastRt.sizeDelta = new Vector2(820f, 48f);
            _toastText = toastGo.AddComponent<Text>();
            _toastText.font = font;
            _toastText.fontSize = 26;
            _toastText.fontStyle = FontStyle.Bold;
            _toastText.alignment = TextAnchor.MiddleCenter;
            _toastText.color = new Color(1f, 0.92f, 0.35f);
            var shadow = toastGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(2f, -2f);

            // Right-side vertical 2000m progress bar
            var barBg = CreatePanel(canvasGo.transform, "AltitudeBarBg", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-36f, 0f), new Vector2(24f, 520f), new Color(0.05f, 0.08f, 0.14f, 0.72f));
            var bgRt = barBg.GetComponent<RectTransform>();
            bgRt.pivot = new Vector2(1f, 0.5f);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(barBg.transform, false);
            _progressFillRt = fillGo.AddComponent<RectTransform>();
            _progressFillRt.anchorMin = new Vector2(0f, 0f);
            _progressFillRt.anchorMax = new Vector2(1f, 0f);
            _progressFillRt.offsetMin = new Vector2(4f, 4f);
            _progressFillRt.offsetMax = new Vector2(-4f, -4f);
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.color = new Color(0.25f, 0.82f, 1f, 0.9f);

            var markerGo = new GameObject("Marker");
            markerGo.transform.SetParent(barBg.transform, false);
            _progressMarker = markerGo.AddComponent<RectTransform>();
            _progressMarker.sizeDelta = new Vector2(32f, 8f);
            var markerImg = markerGo.AddComponent<Image>();
            markerImg.color = new Color(1f, 0.92f, 0.25f);

            // Bottom-left controls hint
            var hintPanel = CreatePanel(canvasGo.transform, "ControlsHint", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 20f), new Vector2(650f, 40f), new Color(0.05f, 0.08f, 0.14f, 0.6f));
            var hintRt = hintPanel.GetComponent<RectTransform>();
            hintRt.pivot = new Vector2(0f, 0f);
            var hintText = CreateText(hintPanel.transform, "HintText", font, 16, FontStyle.Normal, new Color(0.92f, 0.95f, 1f), TextAnchor.MiddleLeft, new Vector2(14f, 0f), new Vector2(624f, 40f));
            var htRt = hintText.GetComponent<RectTransform>();
            htRt.anchorMin = new Vector2(0f, 0f);
            htRt.anchorMax = new Vector2(0f, 1f);
            htRt.pivot = new Vector2(0f, 0.5f);
            htRt.anchoredPosition = new Vector2(14f, 0f);
            hintText.text = "WASD 移動 | Shift 衝刺 | Space 跳躍/抓邊攀爬 | F5 原地插旗存檔 | R 回存檔點 | ESC 滑鼠";
        }

        private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private static Text CreateText(Transform parent, string name, Font font, int fontSize, FontStyle style, Color color, TextAnchor align, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            return txt;
        }
    }
}
