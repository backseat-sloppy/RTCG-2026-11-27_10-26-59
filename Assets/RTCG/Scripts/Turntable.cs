using UnityEngine;

namespace RTCG
{
    public class Turntable : MonoBehaviour
    {
        public float degreesPerSecond = 15f;
        void Update() => transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);
    }
}
