using UnityEngine;

namespace RTS
{
    /// <summary>Angled top-down RTS camera: pan, zoom, edge-scroll, and jump-to.</summary>
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig I;
        public Camera cam;
        public Vector3 focus = new Vector3(20, 0, 20);
        public float distance = 30f, minDistance = 12f, maxDistance = 60f;
        public float pitch = 51f;
        public bool edgeScroll = true;
        Vector3 lastMiddleMouse;

        // touch flick: the drag's last speed keeps the map gliding briefly after the finger lifts
        Vector3 glide;
        Vector3 dragVelocity;
        float lastDragTime;

        void Awake()
        {
            I = this;
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 400f;
            cam.allowDynamicResolution = true;   // the Low tier renders the world at 70% on phones (QualityTier.ApplyRenderScale)
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.064f, 0.094f, 0.125f);
            Apply();
        }

        public void JumpTo(Vector3 p) { glide = Vector3.zero; focus = new Vector3(p.x, 0, p.z); Clamp(); Apply(); }

        public void Zoom(float factor)
        {
            distance = Mathf.Clamp(distance * factor, minDistance, maxDistance);
            Apply();
        }

        /// <summary>Drags the map so the ground under 'from' ends up under 'to'.</summary>
        public void PanScreen(Vector2 from, Vector2 to)
        {
            if (ScreenToGround(from, out var a) && ScreenToGround(to, out var b))
            {
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
                dragVelocity = Vector3.Lerp(dragVelocity, (a - b) / dt, 0.5f);
                lastDragTime = Time.unscaledTime;
                glide = Vector3.zero;
                focus += a - b;
                Clamp();
                Apply();
            }
        }

        public bool ScreenToGround(Vector2 screen, out Vector3 point)
        {
            point = Vector3.zero;
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (plane.Raycast(ray, out float t)) { point = ray.GetPoint(t); return true; }
            return false;
        }

        void LateUpdate()
        {
            var gm = GameManager.I;
            if (gm == null || World.I == null || gm.state == GameState.Menu) { Apply(); return; }
            if (gm.state != GameState.Playing) { Apply(); return; }
            float dt = Time.unscaledDeltaTime;
            float speed = distance * 1.1f;

            Vector3 move = Vector3.zero;
            if (Input.GetKey(KeyCode.LeftArrow)) move.x -= 1;
            if (Input.GetKey(KeyCode.RightArrow)) move.x += 1;
            if (Input.GetKey(KeyCode.UpArrow)) move.z += 1;
            if (Input.GetKey(KeyCode.DownArrow)) move.z -= 1;

            if (!gm.touchMode)
            {
                if (edgeScroll && Application.isFocused && !Application.isEditor)
                {
                    Vector3 m = Input.mousePosition;
                    const float edge = 6f;
                    if (m.x >= 0 && m.x <= edge) move.x -= 1;
                    if (m.x <= Screen.width && m.x >= Screen.width - edge) move.x += 1;
                    if (m.y >= 0 && m.y <= edge) move.z -= 1;
                    if (m.y <= Screen.height && m.y >= Screen.height - edge) move.z += 1;
                }
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f && !HUD.IsPointerOverUI(Input.mousePosition)) Zoom(wheel > 0 ? 0.88f : 1.14f);

                if (Input.GetMouseButtonDown(2)) lastMiddleMouse = Input.mousePosition;
                if (Input.GetMouseButton(2))
                {
                    PanScreen(lastMiddleMouse, Input.mousePosition);
                    lastMiddleMouse = Input.mousePosition;
                }
            }

            // glide after a flick, fading out over about half a second
            if (glide.sqrMagnitude > 0.01f)
            {
                focus += glide * Time.unscaledDeltaTime;
                glide = Vector3.Lerp(glide, Vector3.zero, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
                Clamp();
            }
            if (move.sqrMagnitude > 0f)
            {
                focus += move.normalized * speed * dt;
                Clamp();
            }
            Apply();
        }

        /// <summary>Called when a one-finger drag ends: a quick flick keeps the map moving for a moment.</summary>
        public void EndDrag()
        {
            bool recent = Time.unscaledTime - lastDragTime < 0.08f;
            glide = recent && dragVelocity.magnitude > 4f ? Vector3.ClampMagnitude(dragVelocity, 80f) : Vector3.zero;
            dragVelocity = Vector3.zero;
        }

        /// <summary>Stops any glide (a new touch, a jump).</summary>
        public void StopGlide() { glide = Vector3.zero; dragVelocity = Vector3.zero; }

        void Clamp()
        {
            if (World.I == null) return;
            focus.x = Mathf.Clamp(focus.x, 0f, World.I.width);
            focus.z = Mathf.Clamp(focus.z, -6f, World.I.height - 8f);
        }

        void Apply()
        {
            if (cam == null) return;
            float rad = pitch * Mathf.Deg2Rad;
            cam.transform.position = focus + new Vector3(0f, Mathf.Sin(rad) * distance, -Mathf.Cos(rad) * distance);
            cam.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        readonly Vector3[] corners = new Vector3[4];
        readonly Vector2[] screenCorners = new Vector2[4];

        /// <summary>Ground footprint of the view. Returns the same array every call (no allocation); copy it if you keep it.</summary>
        public Vector3[] ViewCorners()
        {
            var pts = corners;
            var screen = screenCorners;
            screen[0] = new Vector2(0, 0); screen[1] = new Vector2(Screen.width, 0); screen[2] = new Vector2(Screen.width, Screen.height); screen[3] = new Vector2(0, Screen.height);
            for (int i = 0; i < 4; i++)
            {
                if (!ScreenToGround(screen[i], out pts[i]))
                    pts[i] = focus;
            }
            return pts;
        }
    }
}
