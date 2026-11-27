using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// Drives LiquidShader: sloshing tilt + waves that follow the real HDRP ocean.
//  - Container acceleration tilts the liquid surface by -a/g (a damped spring, so it overshoots and settles).
//  - The ocean's slope at the monkey adds to that tilt, its wind speed sets the wave height,
//    and its wind direction sets the wave direction.
// Fill is a normal material property (0..1), so this script doesn't touch it.
[ExecuteAlways, RequireComponent(typeof(Renderer))]
public class OceanLiquid : MonoBehaviour
{
    public int materialIndex = 0;                 // slot holding LiquidShader

    [Header("Ocean coupling")]
    public WaterSurface ocean;                    // the scene's Ocean (needs Script Interactions on)
    public float swellToTilt = 0.5f;              // how much the sea's slope tilts the liquid
    public float windToWaves = 0.002f;            // wave height (m) per km/h of ocean wind
    public float fallbackAmplitude = 0.06f;       // used when no ocean is linked

    [Header("Slosh spring")]
    public float frequency = 1.2f;                // Hz
    [Range(0f, 1f)] public float dampingRatio = 0.15f;
    public float maxSlope = 0.5f;

    Renderer rend; MaterialPropertyBlock mpb;
    Vector3 lastPos, lastVel; bool primed;
    Vector2 slope, slopeVel;
    WaterSearchParameters search; WaterSearchResult found;

    static readonly int TiltId = Shader.PropertyToID("_Tilt");
    static readonly int DirId = Shader.PropertyToID("_WaveDirection");
    static readonly int AmpId = Shader.PropertyToID("_WaveAmplitude");

    void OnEnable() { rend = GetComponent<Renderer>(); mpb ??= new MaterialPropertyBlock(); primed = false; }

    void LateUpdate()
    {
        float dt = Application.isPlaying ? Time.deltaTime : 1f / 60f;
        if (dt <= 0f) return;
        Vector3 centre = rend.bounds.center;

        // 1. Container acceleration -> target tilt
        if (!primed) { lastPos = centre; lastVel = Vector3.zero; found.candidateLocationWS = centre; primed = true; }
        Vector3 vel = (centre - lastPos) / dt;
        Vector3 acc = (vel - lastVel) / dt;
        lastPos = centre; lastVel = vel;
        Vector2 target = new Vector2(-acc.x, -acc.z) / 9.81f;

        // 2. Read the real ocean at the monkey
        Vector2 waveDir = Vector2.right;
        float amplitude = fallbackAmplitude;
        if (ocean != null && ocean.scriptInteractions)
        {
            search.startPositionWS = found.candidateLocationWS;
            search.targetPositionWS = centre;
            search.error = 0.01f;
            search.maxIterations = 8;
            search.includeDeformation = true;
            search.outputNormal = true;
            if (ocean.ProjectPointOnWaterSurface(search, out found))
            {
                Vector3 n = found.normalWS;
                if (n.y > 0.1f) target += new Vector2(-n.x / n.y, -n.z / n.y) * swellToTilt;
            }
            float a = ocean.largeOrientationValue * Mathf.Deg2Rad;
            waveDir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            amplitude = ocean.largeWindSpeed * windToWaves;
        }

        // 3. Damped spring towards the target tilt
        float w = 2f * Mathf.PI * frequency;
        slopeVel += (-w * w * (slope - target) - 2f * dampingRatio * w * slopeVel) * dt;
        slope = Vector2.ClampMagnitude(slope + slopeVel * dt, maxSlope);

        // 4. Push to the liquid material
        rend.GetPropertyBlock(mpb, materialIndex);
        mpb.SetVector(TiltId, slope);
        mpb.SetVector(DirId, waveDir);
        mpb.SetFloat(AmpId, amplitude);
        rend.SetPropertyBlock(mpb, materialIndex);
    }
}
