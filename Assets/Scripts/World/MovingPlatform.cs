using UnityEngine;

namespace OnlyUp
{
    [DefaultExecutionOrder(-50)]
    public class MovingPlatform : MonoBehaviour
    {
        public Vector3 moveOffset = new Vector3(4f, 0f, 0f);
        public float cycleSeconds = 4.5f;
        public float phaseOffset = 0f;

        private Vector3 _origin;
        private Vector3 _previousPosition;

        public Vector3 LastFrameDelta { get; private set; }

        private void Awake()
        {
            _origin = transform.position;
            _previousPosition = _origin;
        }

        private void OnEnable()
        {
            _previousPosition = transform.position;
            LastFrameDelta = Vector3.zero;
        }

        private void Update()
        {
            if (cycleSeconds <= 0.05f) return;

            float t = (Time.time / cycleSeconds + phaseOffset) * Mathf.PI * 2f;
            float factor = 0.5f - 0.5f * Mathf.Cos(t);
            Vector3 nextPos = _origin + moveOffset * factor;

            LastFrameDelta = nextPos - _previousPosition;
            transform.position = nextPos;
            _previousPosition = nextPos;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 start = Application.isPlaying ? _origin : transform.position;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(start, start + moveOffset);
            Gizmos.DrawWireSphere(start + moveOffset, 0.35f);
        }
    }
}
