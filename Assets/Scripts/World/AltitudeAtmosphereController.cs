using UnityEngine;

namespace OnlyUp
{
    public class AltitudeAtmosphereController : MonoBehaviour
    {
        public Transform player;
        public Camera mainCamera;
        public Light directionalLight;
        public float summitHeight = 2000f;

        private static readonly float[] Heights = { 0f, 400f, 800f, 1200f, 1600f, 2000f };

        private static readonly Color[] SkyColors =
        {
            new Color(0.56f, 0.78f, 0.96f), // 0m: Sunny Old Town
            new Color(0.84f, 0.72f, 0.58f), // 400m: Golden Industrial Haze
            new Color(0.45f, 0.74f, 0.98f), // 800m: Above Clouds
            new Color(0.22f, 0.42f, 0.78f), // 1200m: Sky Citadel
            new Color(0.08f, 0.14f, 0.34f), // 1600m: Twilight Stratosphere
            new Color(0.02f, 0.03f, 0.09f)  // 2000m: Edge of Space
        };

        private static readonly Color[] FogColors =
        {
            new Color(0.72f, 0.84f, 0.94f),
            new Color(0.86f, 0.76f, 0.64f),
            new Color(0.78f, 0.88f, 0.98f),
            new Color(0.32f, 0.48f, 0.75f),
            new Color(0.10f, 0.16f, 0.32f),
            new Color(0.03f, 0.05f, 0.12f)
        };

        private static readonly Color[] SunColors =
        {
            new Color(1.00f, 0.95f, 0.86f),
            new Color(1.00f, 0.84f, 0.62f),
            new Color(0.96f, 0.98f, 1.00f),
            new Color(0.82f, 0.88f, 1.00f),
            new Color(0.72f, 0.80f, 1.00f),
            new Color(0.95f, 0.96f, 1.00f)
        };

        private static readonly float[] FogDensities = { 0.0022f, 0.0028f, 0.0018f, 0.0014f, 0.0008f, 0.00018f };

        private void Start()
        {
            if (player == null)
            {
                var pc = FindFirstObjectByType<OnlyUpPlayerController>();
                if (pc != null) player = pc.transform;
            }
            if (mainCamera == null) mainCamera = Camera.main;
            if (directionalLight == null)
            {
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (l.type == LightType.Directional)
                    {
                        directionalLight = l;
                        break;
                    }
                }
            }

            if (mainCamera != null)
            {
                mainCamera.clearFlags = CameraClearFlags.SolidColor;
                mainCamera.farClipPlane = 6000f;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
        }

        private void Update()
        {
            if (player == null) return;

            float y = Mathf.Clamp(player.position.y, 0f, summitHeight);
            int idx = 0;
            while (idx < Heights.Length - 2 && y > Heights[idx + 1])
            {
                idx++;
            }

            float t = Mathf.InverseLerp(Heights[idx], Heights[idx + 1], y);
            Color sky = Color.Lerp(SkyColors[idx], SkyColors[idx + 1], t);
            Color fog = Color.Lerp(FogColors[idx], FogColors[idx + 1], t);
            Color sun = Color.Lerp(SunColors[idx], SunColors[idx + 1], t);
            float fogDensity = Mathf.Lerp(FogDensities[idx], FogDensities[idx + 1], t);

            if (mainCamera != null)
            {
                mainCamera.backgroundColor = sky;
            }

            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.ambientLight = Color.Lerp(sky * 0.65f, Color.white * 0.45f, 0.3f);

            if (directionalLight != null)
            {
                directionalLight.color = sun;
                directionalLight.intensity = Mathf.Lerp(1.25f, 1.6f, y / summitHeight);
            }
        }

        public static string GetZoneName(float altitude)
        {
            if (altitude < 400f)  return "Zone 1 · 舊城屋頂區 (0-400m)";
            if (altitude < 800f)  return "Zone 2 · 工業吊裝區 (400-800m)";
            if (altitude < 1200f) return "Zone 3 · 懸浮聚落 (800-1200m)";
            if (altitude < 1600f) return "Zone 4 · 雲端高塔 (1200-1600m)";
            if (altitude < 2000f) return "Zone 5 · 平流層之巔 (1600-2000m)";
            return "SUMMIT · 2000m 登頂完成！";
        }
    }
}
