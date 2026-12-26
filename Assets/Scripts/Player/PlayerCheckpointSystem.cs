using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OnlyUp
{
    [RequireComponent(typeof(OnlyUpPlayerController))]
    public class PlayerCheckpointSystem : MonoBehaviour
    {
        [Header("Checkpoint Options")]
        [Tooltip("Allow dropping a personal quick-save flag while grounded with F5.")]
        public bool allowManualQuickSave = true;
        public float voidFallResetY = -25f;

        private OnlyUpPlayerController _controller;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _checkpointPosition;
        private Quaternion _checkpointRotation;
        private string _checkpointLabel = "起點 (0m)";
        private GameObject _manualFlagMarker;

        public float CurrentAltitude => Mathf.Max(0f, transform.position.y);
        public float PeakAltitude { get; private set; }
        public float ElapsedTime { get; private set; }
        public bool HasReachedSummit { get; private set; }
        public string CheckpointLabel => _checkpointLabel;
        public Vector3 CheckpointPosition => _checkpointPosition;

        public event Action<string> OnStatusMessage;

        private void Awake()
        {
            _controller = GetComponent<OnlyUpPlayerController>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            _checkpointPosition = _spawnPosition;
            _checkpointRotation = _spawnRotation;
        }

        private void Update()
        {
            if (!HasReachedSummit)
            {
                ElapsedTime += Time.deltaTime;
            }

            if (CurrentAltitude > PeakAltitude)
            {
                PeakAltitude = CurrentAltitude;
            }

            // Safety catch if falling below the world floor
            if (transform.position.y < voidFallResetY)
            {
                RespawnAtCheckpoint("掉出邊界，已傳回存檔點");
            }

            var kb = Keyboard.current;
            if (kb == null) return;

            // R: return to last saved checkpoint
            if (kb.rKey.wasPressedThisFrame)
            {
                RespawnAtCheckpoint($"已傳回存檔點：{_checkpointLabel}");
            }

            // F5: drop personal quick-save checkpoint while standing on solid ground
            if (allowManualQuickSave && kb.f5Key.wasPressedThisFrame)
            {
                if (_controller.IsGrounded && !_controller.IsClimbing)
                {
                    SetManualQuickSave(transform.position, transform.rotation);
                }
                else
                {
                    OnStatusMessage?.Invoke("需站在地面上才能按 F5 插旗存檔");
                }
            }
        }

        public void SetCheckpoint(Vector3 position, Quaternion rotation, string label)
        {
            _checkpointPosition = position + Vector3.up * 0.2f;
            _checkpointRotation = rotation;
            _checkpointLabel = label;
            OnStatusMessage?.Invoke($"已儲存存檔點：{label}");
        }

        private void SetManualQuickSave(Vector3 position, Quaternion rotation)
        {
            string label = $"自訂旗幟 ({position.y:F1}m)";
            _checkpointPosition = position + Vector3.up * 0.15f;
            _checkpointRotation = rotation;
            _checkpointLabel = label;

            if (_manualFlagMarker == null)
            {
                _manualFlagMarker = CreateVisualFlagMarker();
            }
            _manualFlagMarker.transform.position = position;
            OnStatusMessage?.Invoke($"已插旗存檔：{position.y:F1}m（按 R 返回）");
        }

        public void RespawnAtCheckpoint(string message = null)
        {
            _controller.TeleportTo(_checkpointPosition, _checkpointRotation);
            if (!string.IsNullOrEmpty(message))
            {
                OnStatusMessage?.Invoke(message);
            }
        }

        public void NotifySummitReached()
        {
            if (HasReachedSummit) return;
            HasReachedSummit = true;
            TimeSpan ts = TimeSpan.FromSeconds(ElapsedTime);
            OnStatusMessage?.Invoke($"恭喜登頂 2,000m！通關時間 {ts.Minutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 100}");
        }

        private static GameObject CreateVisualFlagMarker()
        {
            var root = new GameObject("ManualQuickSaveFlag");
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.transform.SetParent(root.transform, false);
            pole.transform.localScale = new Vector3(0.08f, 1.1f, 0.08f);
            pole.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            Destroy(pole.GetComponent<Collider>());

            var flag = GameObject.CreatePrimitive(PrimitiveType.Cube);
            flag.transform.SetParent(root.transform, false);
            flag.transform.localScale = new Vector3(0.75f, 0.45f, 0.05f);
            flag.transform.localPosition = new Vector3(0.4f, 1.95f, 0f);
            Destroy(flag.GetComponent<Collider>());

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader);
            Color green = new Color(0.15f, 0.95f, 0.45f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", green);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", green);
            flag.GetComponent<Renderer>().sharedMaterial = mat;

            return root;
        }
    }
}
