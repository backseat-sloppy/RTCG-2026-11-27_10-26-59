using UnityEngine;
using UnityEngine.InputSystem;

namespace RTCG
{
    /// <summary>
    /// Orbit camera. Right mouse drag = orbit, middle drag = pan, scroll = zoom.
    /// Optional auto-rotation (turntable) when the user is not dragging.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        public Vector3 target = new Vector3(0f, 0.07f, 0f);
        public float distance = 0.6f;
        public float yaw = 20f;
        public float pitch = 12f;
        public float minDistance = 0.1f;
        public float maxDistance = 60f;
        public float autoRotateSpeed = 0f;
        public bool enableInput = true;
        public float smoothing = 10f;

        Vector3 m_Target;
        float m_Distance, m_Yaw, m_Pitch;
        bool m_Init;

        void OnEnable()
        {
            m_Target = target; m_Distance = distance; m_Yaw = yaw; m_Pitch = pitch; m_Init = true;
        }

        public void SnapToTarget()
        {
            m_Target = target; m_Distance = distance; m_Yaw = yaw; m_Pitch = pitch;
        }

        void LateUpdate()
        {
            if (!m_Init) OnEnable();
            bool dragging = false;
            var mouse = Mouse.current;
            if (enableInput && mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (mouse.rightButton.isPressed)
                {
                    yaw += delta.x * 0.25f;
                    pitch -= delta.y * 0.25f;
                    dragging = true;
                }
                if (mouse.middleButton.isPressed)
                {
                    target -= (transform.right * delta.x + transform.up * delta.y) * distance * 0.0015f;
                    dragging = true;
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    distance *= scroll > 0 ? 0.9f : 1.1f;
            }
            if (!dragging && Mathf.Abs(autoRotateSpeed) > 0.0001f)
                yaw += autoRotateSpeed * Time.deltaTime;

            pitch = Mathf.Clamp(pitch, -85f, 85f);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);

            float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            m_Target = Vector3.Lerp(m_Target, target, k);
            m_Distance = Mathf.Lerp(m_Distance, distance, k);
            m_Yaw = Mathf.LerpAngle(m_Yaw, yaw, k);
            m_Pitch = Mathf.Lerp(m_Pitch, pitch, k);

            Quaternion rot = Quaternion.Euler(m_Pitch, m_Yaw, 0f);
            transform.SetPositionAndRotation(m_Target + rot * new Vector3(0f, 0f, -m_Distance), rot);
        }
    }
}
