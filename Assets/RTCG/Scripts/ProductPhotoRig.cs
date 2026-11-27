using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace RTCG
{
    /// <summary>
    /// 17 SEP — Product photo. Switches between lighting setups (each a GameObject holding
    /// its lights) with number keys, and spins the turntable with T.
    /// </summary>
    public class ProductPhotoRig : MonoBehaviour
    {
        public GameObject[] setups;
        public string[] setupNames;
        [TextArea] public string[] setupNotes;
        public Transform turntable;
        public float spinSpeed = 20f;

        int m_Current;
        bool m_Spin;

        void Start() => Apply(0);

        public void Apply(int index)
        {
            m_Current = Mathf.Clamp(index, 0, setups.Length - 1);
            for (int i = 0; i < setups.Length; i++)
                if (setups[i] != null) setups[i].SetActive(i == m_Current);
        }

        void Update()
        {
            RTCGHud.PollToggle();
            var k = Keyboard.current;
            if (k == null) return;
            for (int i = 0; i < setups.Length && i < 9; i++)
            {
                KeyControl key = k[(Key)((int)Key.Digit1 + i)];
                if (key.wasPressedThisFrame) Apply(i);
            }
            if (k.tKey.wasPressedThisFrame) m_Spin = !m_Spin;
            if (m_Spin && turntable != null)
                turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        void OnGUI()
        {
            var lines = new System.Collections.Generic.List<string>();
            for (int i = 0; i < setups.Length; i++)
            {
                string n = setupNames != null && i < setupNames.Length ? setupNames[i] : setups[i].name;
                lines.Add(i == m_Current ? $"<color=#FFD25A>▶ {i + 1}  {n}</color>" : $"   {i + 1}  {n}");
            }
            if (setupNotes != null && m_Current < setupNotes.Length)
                lines.Add("\n<i>" + setupNotes[m_Current] + "</i>");
            lines.Add("");
            lines.Add("T: turntable " + RTCGHud.OnOff(m_Spin) + "    RMB drag: orbit   Scroll: zoom");
            RTCGHud.Panel("17 SEP · Product photo — lighting setups", lines.ToArray());
        }
    }
}
