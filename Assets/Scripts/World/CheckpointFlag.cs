using UnityEngine;

namespace OnlyUp
{
    public class CheckpointFlag : MonoBehaviour
    {
        public string checkpointName = "";
        public Renderer beaconRenderer;
        public Color idleColor = new Color(0.15f, 0.72f, 1.0f);
        public Color activatedColor = new Color(0.18f, 0.95f, 0.42f);

        private bool _activated;

        private void Start()
        {
            ApplyColor(_activated ? activatedColor : idleColor);
        }

        private void OnTriggerEnter(Collider other)
        {
            var cp = other.GetComponentInParent<PlayerCheckpointSystem>();
            if (cp == null) return;

            string label = string.IsNullOrWhiteSpace(checkpointName)
                ? $"存檔點 ({transform.position.y:F0}m)"
                : $"{checkpointName} ({transform.position.y:F0}m)";

            cp.SetCheckpoint(transform.position, transform.rotation, label);
            if (!_activated)
            {
                _activated = true;
                ApplyColor(activatedColor);
            }
        }

        private void ApplyColor(Color c)
        {
            if (beaconRenderer == null) return;
            Material mat = beaconRenderer.material;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
        }
    }
}
