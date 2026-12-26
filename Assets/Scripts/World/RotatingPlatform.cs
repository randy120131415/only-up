using UnityEngine;

namespace OnlyUp
{
    [DefaultExecutionOrder(-50)]
    public class RotatingPlatform : MonoBehaviour
    {
        public float degreesPerSecond = 32f;
        public Vector3 localAxis = Vector3.up;

        private Quaternion _lastFrameDeltaRot = Quaternion.identity;

        public float LastFrameYawDelta { get; private set; }

        private void OnEnable()
        {
            _lastFrameDeltaRot = Quaternion.identity;
            LastFrameYawDelta = 0f;
        }

        private void Update()
        {
            float angle = degreesPerSecond * Time.deltaTime;
            Vector3 worldAxis = transform.TransformDirection(localAxis.normalized);
            _lastFrameDeltaRot = Quaternion.AngleAxis(angle, worldAxis);
            LastFrameYawDelta = Vector3.Dot(worldAxis, Vector3.up) * angle;
            transform.Rotate(localAxis, angle, Space.Self);
        }

        public Vector3 ComputePointDelta(Vector3 worldPoint)
        {
            Vector3 pivot = transform.position;
            Vector3 rel = worldPoint - pivot;
            Vector3 rotated = _lastFrameDeltaRot * rel;
            return (pivot + rotated) - worldPoint;
        }
    }
}
