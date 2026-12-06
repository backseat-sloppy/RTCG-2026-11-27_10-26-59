using UnityEngine;
using UnityEngine.InputSystem;

namespace RTCG
{
    // 03 Sep intro to Unity: a big cube made of small cubes.
    // Customisations from the exercise: other rotation direction, Cos scaling, random colours every frame,
    // light moving in a figure 8 / spiral, RaycastAll on click that deactivates everything it passes through,
    // and a distortion band that moves from top to bottom and starts again at a random height.
    public class CubeGrid : MonoBehaviour
    {
        public enum LightPattern { Circle, FigureEight, Spiral }

        public int size = 8;
        public float spacing = 1.2f;
        public Material material;
        public Light movingLight;

        public Vector3 rotationAxis = new Vector3(-1f, 0f, 1f);  // the follow-along rotates around Y
        public float rotationSpeed = 90f;
        public bool useCos = true;
        public bool randomColoursEveryFrame = true;
        public LightPattern lightPattern = LightPattern.FigureEight;
        public bool distortion = true;
        public float distortionSpeed = 3f;

        Transform[] cubes;
        Vector3[] homes;
        Renderer[] renderers;
        MaterialPropertyBlock block;
        float waveY;

        void Start()
        {
            int n = size * size * size;
            cubes = new Transform[n];
            homes = new Vector3[n];
            renderers = new Renderer[n];
            block = new MaterialPropertyBlock();
            float half = (size - 1) * spacing * 0.5f;
            int i = 0;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    for (int z = 0; z < size; z++)
                    {
                        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        c.transform.SetParent(transform, false);
                        homes[i] = new Vector3(x * spacing - half, y * spacing - half, z * spacing - half);
                        c.transform.localPosition = homes[i];
                        renderers[i] = c.GetComponent<Renderer>();
                        if (material != null) renderers[i].sharedMaterial = material;
                        cubes[i++] = c.transform;
                    }
            waveY = half;
        }

        void Update()
        {
            float t = Time.time;
            float half = (size - 1) * spacing * 0.5f;

            // distortion band moving top -> bottom, restarting at a random height
            waveY -= distortionSpeed * Time.deltaTime;
            if (waveY < -half - 1f) waveY = Random.Range(0f, half + 1f);

            for (int i = 0; i < cubes.Length; i++)
            {
                var c = cubes[i];
                if (!c.gameObject.activeSelf) continue;

                c.Rotate(rotationAxis.normalized, rotationSpeed * Time.deltaTime, Space.Self);

                float wave = useCos ? Mathf.Cos(t * 2f + i * 0.1f) : Mathf.Sin(t * 2f + i * 0.1f);
                c.localScale = Vector3.one * (0.6f + 0.3f * wave);

                Vector3 pos = homes[i];
                if (distortion && Mathf.Abs(homes[i].y - waveY) < spacing)
                    pos += Random.insideUnitSphere * 0.4f;
                c.localPosition = pos;

                if (randomColoursEveryFrame)
                {
                    block.SetColor("_BaseColor", Random.ColorHSV(0f, 1f, 0.6f, 1f, 0.7f, 1f));
                    renderers[i].SetPropertyBlock(block);
                }
            }

            MoveLight(t);

            // click: RaycastAll hits every cube along the ray, not only the first, and turns them all off
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Ray ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());
                foreach (var hit in Physics.RaycastAll(ray))
                    hit.collider.gameObject.SetActive(false);
            }
            // right click brings them back
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
                foreach (var c in cubes) c.gameObject.SetActive(true);
        }

        void MoveLight(float t)
        {
            if (movingLight == null) return;
            float r = size * spacing;
            Vector3 p = lightPattern switch
            {
                LightPattern.Circle => new Vector3(Mathf.Cos(t) * r, 0f, Mathf.Sin(t) * r),
                LightPattern.FigureEight => new Vector3(Mathf.Sin(t) * r, 0f, Mathf.Sin(2f * t) * r * 0.5f),
                _ => new Vector3(Mathf.Cos(t * 2f), 0f, Mathf.Sin(t * 2f)) * r * (0.2f + Mathf.PingPong(t * 0.3f, 1f))  // spiral in and out
            };
            movingLight.transform.position = transform.position + p;
        }
    }
}
