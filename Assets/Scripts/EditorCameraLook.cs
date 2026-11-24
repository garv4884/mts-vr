using UnityEngine;
using UnityEngine.EventSystems;

namespace MAGES.Utilities
{
    /// <summary>
    /// Editor & Laptop Camera Controller for MAGES scenes.
    /// Provides smooth head/camera rotation, touch/trackpad dragging,
    /// seamless cursor lock/unlock (never traps your cursor), and optional WASD movement
    /// for convenient testing in the Unity Editor or on laptops/mobile without a VR headset.
    /// </summary>
    [DisallowMultipleComponent]
    public class EditorCameraLook : MonoBehaviour
    {
        [Header("General Settings")]
        [Tooltip("Enable editor camera rotation and movement.")]
        [SerializeField] private bool enableInEditor = true;

        [Tooltip("Also enable when running in non-VR standalone / mobile builds.")]
        [SerializeField] private bool enableInBuilds = true;

        [Header("Mouse & Touch Controls")]
        [Tooltip("Horizontal look sensitivity.")]
        [SerializeField] private float mouseSensitivityX = 2.5f;

        [Tooltip("Vertical look sensitivity.")]
        [SerializeField] private float mouseSensitivityY = 2.5f;

        [Tooltip("Touch / trackpad drag sensitivity.")]
        [SerializeField] private float touchSensitivity = 0.25f;

        [Tooltip("Allow left-click and drag on background to rotate camera (laptop/touch friendly).")]
        [SerializeField] private bool enableLeftClickDrag = true;

        [Tooltip("Allow right-click and hold to look around (flycam style).")]
        [SerializeField] private bool enableRightClickLook = true;

        [Tooltip("Clamp vertical look angle in degrees.")]
        [SerializeField] private float minPitch = -85f;
        [SerializeField] private float maxPitch = 85f;

        [Header("Movement (WASD)")]
        [Tooltip("Allow WASD keyboard navigation when looking around.")]
        [SerializeField] private bool enableKeyboardMovement = true;

        [Tooltip("Standard walking speed in meters per second.")]
        [SerializeField] private float moveSpeed = 2.0f;

        [Tooltip("Sprint multiplier when holding Left Shift.")]
        [SerializeField] private float sprintMultiplier = 2.5f;

        [Header("HUD Overlay")]
        [Tooltip("Show a helpful semi-transparent HUD overlay with controls in Game View.")]
        [SerializeField] private bool showControlsHUD = true;

        // Internal State
        private Camera targetCamera;
        private Transform rigTransform;
        private float currentPitch = 0f;
        private float currentYaw = 0f;
        private bool isRightClickLooking = false;
        private bool isLeftClickDragging = false;
        private bool isCursorLocked = false;
        private Vector3 lastMousePosition;
        private bool isInitialized = false;

        public static EditorCameraLook Instance { get; private set; }

        /// <summary>
        /// Auto-initializes on scene load so testing works immediately without manual scene setup.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
#if UNITY_EDITOR || !UNITY_SERVER
            if (FindFirstObjectByType<EditorCameraLook>() != null) return;

            GameObject go = new GameObject("EditorCameraLook_Manager");
            go.AddComponent<EditorCameraLook>();
            DontDestroyOnLoad(go);
#endif
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            AcquireCameraAndRig();
        }

        private void OnDisable()
        {
            UnlockCursor();
        }

        private void Update()
        {
            if (!IsActiveEnvironment()) return;

            // Dynamically ensure camera and rig references
            if (targetCamera == null || rigTransform == null)
            {
                AcquireCameraAndRig();
                if (targetCamera == null) return;
            }

            HandleCursorToggleInputs();
            HandleMouseLook();
            HandleTouchLook();
            HandleMovement();
        }

        private bool IsActiveEnvironment()
        {
#if UNITY_EDITOR
            return enableInEditor;
#else
            // Mouse/keyboard/touch desktop look is meaningless inside a headset and only costs
            // a per-frame Update (and could move the rig from stray input), so stay idle while an
            // XR display is running (e.g. the standalone Quest build).
            return enableInBuilds && !UnityEngine.XR.XRSettings.isDeviceActive;
#endif
        }

        private void AcquireCameraAndRig()
        {
            // 1. Try finding MAGES Rig
            var rig = MAGES.Hub.Instance?.Rig;
            if (rig != null)
            {
                rigTransform = rig.transform;
                targetCamera = rig.HeadCamera;
                if (targetCamera == null && rig.HeadPoint != null)
                {
                    targetCamera = rig.HeadPoint.GetComponent<Camera>();
                }
            }

            // 2. Fallback to Camera.main or any active camera
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null)
                {
                    targetCamera = FindFirstObjectByType<Camera>();
                }
                if (targetCamera != null && rigTransform == null)
                {
                    rigTransform = targetCamera.transform.parent != null ? targetCamera.transform.parent : targetCamera.transform;
                }
            }

            // Initialize pitch/yaw from current camera orientation
            if (targetCamera != null && !isInitialized)
            {
                Vector3 currentEuler = targetCamera.transform.eulerAngles;
                currentPitch = currentEuler.x;
                if (currentPitch > 180f) currentPitch -= 360f;
                currentYaw = currentEuler.y;
                isInitialized = true;
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Mouse Look & Cursor Locking
        // ──────────────────────────────────────────────────────────────────────────

        private void HandleCursorToggleInputs()
        {
            // Toggle cursor lock with Tab or Backquote (`)
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.BackQuote))
            {
                if (isCursorLocked)
                {
                    UnlockCursor();
                }
                else
                {
                    LockCursor();
                }
            }

            // Escape key ALWAYS releases and unlocks the mouse pointer immediately
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                UnlockCursor();
                isRightClickLooking = false;
                isLeftClickDragging = false;
            }

            // Toggle HUD overlay with 'H'
            if (Input.GetKeyDown(KeyCode.H))
            {
                showControlsHUD = !showControlsHUD;
            }
        }

        private void HandleMouseLook()
        {
            // Mode 1: Right-Click Hold-to-Look (Flycam style)
            if (enableRightClickLook)
            {
                if (Input.GetMouseButtonDown(1))
                {
                    isRightClickLooking = true;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                else if (Input.GetMouseButtonUp(1))
                {
                    isRightClickLooking = false;
                    if (!isCursorLocked)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                }
            }

            // Mode 2: Left-Click & Drag (Mobile / Trackpad friendly)
            if (enableLeftClickDrag && !isRightClickLooking && !isCursorLocked)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    // Ignore clicks on UI elements (so buttons, dialogs, sliders remain clickable)
                    bool isOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                    if (!isOverUI)
                    {
                        isLeftClickDragging = true;
                        lastMousePosition = Input.mousePosition;
                    }
                }
                else if (Input.GetMouseButtonUp(0))
                {
                    isLeftClickDragging = false;
                }

                if (isLeftClickDragging)
                {
                    Vector3 delta = Input.mousePosition - lastMousePosition;
                    lastMousePosition = Input.mousePosition;

                    ApplyRotationDelta(delta.x * touchSensitivity, -delta.y * touchSensitivity);
                    return;
                }
            }

            // Continuous rotation when RMB is held or cursor is locked via Tab
            if (isRightClickLooking || isCursorLocked)
            {
                float mouseX = Input.GetAxis("Mouse X") * mouseSensitivityX;
                float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivityY;

                ApplyRotationDelta(mouseX, -mouseY);
            }
        }

        private void HandleTouchLook()
        {
            if (Input.touchCount == 1)
            {
                Touch touch = Input.GetTouch(0);

                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.fingerId))
                {
                    return;
                }

                if (touch.phase == TouchPhase.Moved)
                {
                    ApplyRotationDelta(touch.deltaPosition.x * touchSensitivity, -touch.deltaPosition.y * touchSensitivity);
                }
            }
        }

        private void ApplyRotationDelta(float deltaYaw, float deltaPitch)
        {
            if (targetCamera == null) return;

            currentPitch = Mathf.Clamp(currentPitch + deltaPitch, minPitch, maxPitch);

            // Rotate rig horizontally (Yaw) so whole avatar and forward vectors rotate
            if (rigTransform != null && rigTransform != targetCamera.transform)
            {
                rigTransform.Rotate(Vector3.up, deltaYaw, Space.World);
                targetCamera.transform.localRotation = Quaternion.Euler(currentPitch, 0f, 0f);
            }
            else
            {
                currentYaw += deltaYaw;
                targetCamera.transform.localRotation = Quaternion.Euler(currentPitch, currentYaw, 0f);
            }
        }

        public void LockCursor()
        {
            isCursorLocked = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void UnlockCursor()
        {
            isCursorLocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Movement Navigation (WASD + QE + Shift)
        // ──────────────────────────────────────────────────────────────────────────

        private void HandleMovement()
        {
            if (!enableKeyboardMovement || targetCamera == null) return;

            // Only allow WASD movement when looking around (RMB held or cursor locked)
            // so typing in input fields or text boxes isn't hijacked
            if (!isRightClickLooking && !isCursorLocked && !isLeftClickDragging) return;

            float currentSpeed = moveSpeed;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
            {
                currentSpeed *= sprintMultiplier;
            }

            // Adjust speed with mouse scroll wheel
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f)
            {
                moveSpeed = Mathf.Clamp(moveSpeed + scroll * 2.0f, 0.5f, 15.0f);
            }

            Vector3 moveDir = Vector3.zero;

            Vector3 forward = targetCamera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f) forward.Normalize();

            Vector3 right = targetCamera.transform.right;
            right.y = 0f;
            if (right.sqrMagnitude > 0.001f) right.Normalize();

            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) moveDir += forward;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) moveDir -= forward;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) moveDir += right;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) moveDir -= right;
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space)) moveDir += Vector3.up;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.C)) moveDir -= Vector3.up;

            if (moveDir.sqrMagnitude > 0.001f)
            {
                moveDir.Normalize();
                Transform objToMove = rigTransform != null ? rigTransform : targetCamera.transform;
                objToMove.position += moveDir * (currentSpeed * Time.deltaTime);
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // On-Screen Controls HUD
        // ──────────────────────────────────────────────────────────────────────────

        private void OnGUI()
        {
            if (!showControlsHUD || !IsActiveEnvironment()) return;

            // Draw compact, sleek semi-transparent control badge in top-left
            int width = 340;
            int height = isCursorLocked ? 75 : 95;
            Rect boxRect = new Rect(14, 14, width, height);

            GUI.color = new Color(0.08f, 0.08f, 0.12f, 0.85f);
            GUI.Box(boxRect, GUIContent.none);
            GUI.color = Color.white;

            GUILayout.BeginArea(new Rect(22, 18, width - 16, height - 8));

            string modeText = isCursorLocked ? "<color=#00FF99>LOCKED</color> (Free-Look)" : "<color=#66CCFF>FREE</color> (Click to interact)";
            GUILayout.Label($"<b>🎥 EDITOR CAMERA LOOK</b>  [Mouse: {modeText}]", GetTitleStyle());

            GUILayout.Label(
                "• <b>Right-Click Drag:</b> Look (Auto-unlocks on release)\n" +
                "• <b>Left-Click Drag:</b> Touch / Trackpad Look\n" +
                "• <b>WASD / QE + Shift:</b> Walk & Fly | <b>H:</b> Hide HUD", GetBodyStyle());

            GUILayout.EndArea();

            // Clickable one-touch button to lock/unlock for laptops without right-click
            Rect btnRect = new Rect(14, 14 + height + 6, 170, 28);
            string btnText = isCursorLocked ? "🔓 Free Mouse (Tab)" : "🔒 Lock Mouse (Tab)";
            if (GUI.Button(btnRect, btnText))
            {
                if (isCursorLocked) UnlockCursor();
                else LockCursor();
            }
        }

        private GUIStyle titleStyle;
        private GUIStyle GetTitleStyle()
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    richText = true,
                    normal = { textColor = Color.white }
                };
            }
            return titleStyle;
        }

        private GUIStyle bodyStyle;
        private GUIStyle GetBodyStyle()
        {
            if (bodyStyle == null)
            {
                bodyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    richText = true,
                    normal = { textColor = new Color(0.85f, 0.85f, 0.90f) }
                };
            }
            return bodyStyle;
        }
    }
}
