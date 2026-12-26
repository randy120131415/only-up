using UnityEngine;

namespace OnlyUp
{
    public class BouncePad : MonoBehaviour
    {
        [Tooltip("Upward launch speed in m/s (24 m/s reaches ~13m height with g=22).")]
        public float launchSpeed = 23.5f;
        [Tooltip("Optional forward launch boost along transform.forward for wide sky-gap vaults.")]
        public float forwardLaunchSpeed = 0f;
        public float cooldown = 0.25f;
        public Transform visualDisc;

        private float _lastTriggerTime = -10f;
        private Vector3 _visualBaseScale = Vector3.one;

        private void Awake()
        {
            if (visualDisc != null)
            {
                _visualBaseScale = visualDisc.localScale;
            }
        }

        private void Update()
        {
            if (visualDisc != null)
            {
                visualDisc.localScale = Vector3.Lerp(visualDisc.localScale, _visualBaseScale, 12f * Time.deltaTime);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time - _lastTriggerTime < cooldown) return;

            var player = other.GetComponentInParent<OnlyUpPlayerController>();
            if (player == null) return;

            _lastTriggerTime = Time.time;
            Vector3 launchVel = transform.up * launchSpeed + transform.forward * forwardLaunchSpeed;
            player.Launch(launchVel);

            if (visualDisc != null)
            {
                visualDisc.localScale = new Vector3(_visualBaseScale.x * 1.25f, _visualBaseScale.y * 0.45f, _visualBaseScale.z * 1.25f);
            }
        }
    }
}
