using UnityEngine;

namespace OnlyUp
{
    public class SummitGoal : MonoBehaviour
    {
        public Transform rotatingRing;
        public float ringSpinSpeed = 45f;

        private void Update()
        {
            if (rotatingRing != null)
            {
                rotatingRing.Rotate(Vector3.up, ringSpinSpeed * Time.deltaTime, Space.Self);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            var cp = other.GetComponentInParent<PlayerCheckpointSystem>();
            if (cp != null)
            {
                cp.NotifySummitReached();
            }
        }
    }
}
