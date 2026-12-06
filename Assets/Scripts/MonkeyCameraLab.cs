using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// "Treat the camera in your rendering engine as an actual camera."
/// Aperture, shutter speed and ISO are the only exposure controls, and each one also drives
/// its physical side effect: aperture -> depth of field and lens vignetting, shutter -> motion
/// blur, ISO -> sensor noise (film grain). A real light meter (<see cref="CameraLightMeter"/>)
/// drives aperture-/shutter-priority auto exposure with asymmetric eye-adaptation timing, and
/// white balance works like a camera's: Kelvin presets or gray-world auto white balance.
/// Bloom and screen-space lens flare react to the HDR highlights (sun, practical lantern).
/// </summary>
[RequireComponent(typeof(Camera))]
public sealed class MonkeyCameraLab : MonoBehaviour
{
    public Volume volume;
    public Light sunlight;
    public float subjectFocus;
    public float backgroundFocus;

    [Header("Camera body")]
    [Tooltip("Optional. Found by name (\"Monkey…\") when empty.")]
    public Transform subject;
    [Tooltip("Post exposure (EV) = calibration − EV100. 15 = the sunny-16 rule: the authored daylight shot meters at EV 15.")]
    public float calibration = 15f;
    public float slowestHandheldShutter = 1 / 60f;
    public float maxAutoIso = 6400;

    [Header("Eye adaptation (rate per second)")]
    public float adaptToBright = 3f;
    public float adaptToDark = 1.1f;

    [Header("Practical light")]
    public bool createLantern = true;
    public float lanternIntensity = .006f; // ~10 stops under the sun, like a real lamp

    private enum ExposureMode { Manual, AperturePriority, ShutterPriority }
    private enum FocusMode { Subject, Background, CenterAF, Point }
    private enum WhiteBalanceMode { Daylight, Auto, Shade, Tungsten, Off }

    private static readonly float[] Apertures = { 1.4f, 1.8f, 2f, 2.8f, 4f, 5.6f, 8f, 11f, 16f, 22f };
    private static readonly float[] Shutters =
        { 1 / 8000f, 1 / 4000f, 1 / 2000f, 1 / 1000f, 1 / 500f, 1 / 250f, 1 / 125f, 1 / 60f, 1 / 30f, 1 / 15f, 1 / 8f, 1 / 4f };
    private static readonly float[] Isos = { 100, 200, 400, 800, 1600, 3200, 6400, 12800 };
    private static readonly float[] FocalLengths = { 18, 24, 35, 50, 70, 85, 135 };
    private static readonly string[] PresetNames =
        { "1 Portrait 70mm f/2", "2 Landscape 35mm f/11", "3 Into the sun 18mm f/11", "4 Slow shutter orbit 1/15 + ND", "5 Night 50mm, lantern, auto ISO" };

    private Camera cam;
    private CameraLightMeter meter;
    private DepthOfField dof;
    private Bloom bloom;
    private ColorAdjustments color;
    private Vignette vignette;
    private MotionBlur blur;
    private FilmGrain grain;
    private ScreenSpaceLensFlare flare;

    private ExposureMode mode = ExposureMode.AperturePriority;
    private FocusMode focusMode = FocusMode.Subject;
    private WhiteBalanceMode whiteBalance = WhiteBalanceMode.Daylight; // like a camera on "sunny": the 4800K sun stays warm
    private float aperture = 2.8f, shutter = 1 / 4000f, iso = 100;
    private float focal, focalTarget, compensation;
    private float neededEv, adaptedEv, appliedEv, ndStops;
    private float meteredGrey;           // log2 luminance that maps to middle grey (calibrated once)
    private bool calibrated;
    private float focusDistance;
    private Vector3 focusPoint;
    private Color whiteBalanceGain = Color.white;
    private string presetName = PresetNames[0];

    private enum HudLevel { Clean, Viewfinder, Full }
    private HudLevel hud = HudLevel.Viewfinder;
    private string toast;
    private float toastTime = -10;
    private bool effectsOn = true;
    private bool sunOn = true, night, orbiting;
    private Light lantern, skyFill;
    private Renderer lanternBulb;
    private Material sky;
    private SphericalHarmonicsL2 dayAmbient;
    private float daySkyExposure = 1, dayFill, bloomThreshold = 1, homeFocal;
    private Color dayFog, daySkyColor, dayEquatorColor, dayGroundColor;
    private float dayReflection = 1;
    private CameraClearFlags dayClearFlags = CameraClearFlags.Skybox;
    private Pose home;

    private static readonly Rect HelpRect = new Rect(12, 12, 250, 150);

    // ---------------------------------------------------------------- setup

    private void Awake()
    {
        cam = GetComponent<Camera>();
        cam.usePhysicalProperties = true;
        focal = focalTarget = homeFocal = cam.focalLength;
        aperture = cam.aperture;
        home = new Pose(transform.position, transform.rotation);

        var profile = volume.profile; // runtime copy, the asset is untouched
        dof = Effect<DepthOfField>(profile);
        bloom = Effect<Bloom>(profile);
        color = Effect<ColorAdjustments>(profile);
        vignette = Effect<Vignette>(profile);
        blur = Effect<MotionBlur>(profile);
        grain = Effect<FilmGrain>(profile);
        flare = Effect<ScreenSpaceLensFlare>(profile);

        dof.mode.Override(DepthOfFieldMode.Bokeh);
        dof.bladeCount.Override(6);
        dof.focusDistance.overrideState = dof.aperture.overrideState = dof.focalLength.overrideState = true;
        color.postExposure.overrideState = color.colorFilter.overrideState = true;
        vignette.intensity.overrideState = true;
        blur.mode.Override(MotionBlurMode.CameraAndObjects);
        blur.quality.Override(MotionBlurQuality.High);
        blur.clamp.Override(.2f);
        blur.intensity.overrideState = true;
        grain.type.Override(FilmGrainLookup.Thin2);
        grain.response.Override(.75f);
        grain.intensity.overrideState = true;
        bloomThreshold = bloom.threshold.value;
        bloom.threshold.overrideState = true;
        flare.intensity.Override(1.1f);
        flare.streaksIntensity.Override(.5f);
        flare.chromaticAbberationIntensity.Override(.6f);

        if (subject == null)
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name.StartsWith("Monkey")) subject = root.transform;

        AddFocusColliders();
        CaptureDaylight();
        if (createLantern) CreateLantern();

        meter = gameObject.AddComponent<CameraLightMeter>();
        meter.Init(cam);
        focusDistance = subjectFocus > 0 ? subjectFocus : 4;
    }

    private static T Effect<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (!profile.TryGet(out T effect)) effect = profile.Add<T>();
        effect.active = true;
        return effect;
    }

    private static void AddFocusColliders()
    {
        // Autofocus needs something to hit; grass is skipped so AF locks onto solid subjects.
        foreach (var renderer in FindObjectsByType<MeshRenderer>())
        {
            if (renderer.GetComponent<Collider>() != null) continue;
            var material = renderer.sharedMaterial;
            if (material != null && material.name.Contains("Grass")) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
        }
    }

    private void CaptureDaylight()
    {
        dayAmbient = RenderSettings.ambientProbe;
        dayFog = RenderSettings.fogColor;
        daySkyColor = RenderSettings.ambientSkyColor;
        dayEquatorColor = RenderSettings.ambientEquatorColor;
        dayGroundColor = RenderSettings.ambientGroundColor;
        dayReflection = RenderSettings.reflectionIntensity;
        dayClearFlags = cam.clearFlags;
        if (RenderSettings.skybox != null)
        {
            sky = new Material(RenderSettings.skybox);   // instance: never edits the asset
            RenderSettings.skybox = sky;
            if (sky.HasProperty("_Exposure")) daySkyExposure = sky.GetFloat("_Exposure");
        }
        var fill = GameObject.Find("Cool sky bounce");
        if (fill != null && fill.TryGetComponent(out skyFill)) dayFill = skyFill.intensity;
    }

    private void CreateLantern()
    {
        var center = SubjectCenter();
        // Beside the monkey on the camera-right side, in the empty part of the portrait frames.
        var towardCamera = home.position - center;
        towardCamera.y = 0;
        towardCamera.Normalize();
        var cameraRight = Vector3.Cross(Vector3.up, -towardCamera);
        var spot = center + cameraRight * .6f + towardCamera * .2f;
        spot.y = Ground(spot) + .06f;

        lantern = new GameObject("Practical lantern (runtime)").AddComponent<Light>();
        lantern.transform.position = spot + Vector3.up * .02f;
        lantern.type = LightType.Point;
        lantern.useColorTemperature = true;
        lantern.colorTemperature = 2700;   // tungsten
        lantern.intensity = lanternIntensity;
        lantern.range = 6;
        lantern.shadows = LightShadows.Soft;

        var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bulb.name = "Lantern bulb";
        bulb.transform.SetParent(lantern.transform, false);
        bulb.transform.position = spot;
        bulb.transform.localScale = Vector3.one * .09f;
        Destroy(bulb.GetComponent<Collider>());
        lanternBulb = bulb.GetComponent<Renderer>();
        lanternBulb.shadowCastingMode = ShadowCastingMode.Off;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", new Color(.05f, .04f, .03f));
        material.SetColor("_EmissionColor", Mathf.CorrelatedColorTemperatureToRGB(2700) * .6f);
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        lanternBulb.sharedMaterial = material;
    }

    // ---------------------------------------------------------------- frame

    private void Update()
    {
        if (meter == null || dof == null) return; // scripts were hot-reloaded in Play mode: restart Play
        HandleInput();
        UpdateLighting();
        UpdateFocus();
        UpdateExposure();
        UpdateWhiteBalance();
        ApplyCamera();
        if (orbiting) transform.RotateAround(SubjectCenter(), Vector3.up, 24f * Time.deltaTime);
    }

    private void HandleInput()
    {
        // Deliberately few controls: presets show each effect, the rest are the lecture's core knobs.
        var k = Keyboard.current;
        if (k == null) return;

        if (k.hKey.wasPressedThisFrame)
        {
            // Viewfinder -> Full -> Clean -> Viewfinder
            hud = hud switch { HudLevel.Viewfinder => HudLevel.Full, HudLevel.Full => HudLevel.Clean, _ => HudLevel.Viewfinder };
            Toast(hud switch { HudLevel.Full => "Full HUD", HudLevel.Clean => "Clean frame (H to bring back)", _ => "Viewfinder" });
        }
        if (k.rKey.wasPressedThisFrame) { ResetLab(); Toast(presetName); }
        if (k.pKey.wasPressedThisFrame) SaveShot();
        for (int i = 0; i < 5; i++)
            if (k[Key.Digit1 + i].wasPressedThisFrame) { Preset(i); Toast(presetName); }

        // Touching the aperture puts the camera in aperture priority, touching the shutter in
        // shutter priority; auto exposure always solves for the rest.
        if (k.upArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame)
        {
            mode = ExposureMode.AperturePriority;
            aperture = Step(Apertures, aperture, k.upArrowKey.wasPressedThisFrame ? -1 : +1);
            Toast($"Aperture f/{aperture:0.0}");
        }
        if (k.leftArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame)
        {
            mode = ExposureMode.ShutterPriority;
            shutter = Step(Shutters, shutter, k.rightArrowKey.wasPressedThisFrame ? -1 : +1);
            Toast($"Shutter 1/{Mathf.RoundToInt(1 / shutter)}");
        }

        if (k.lKey.wasPressedThisFrame) { sunOn = !sunOn; Toast(sunOn ? "Sun on" : "Sun off"); }
        if (k.nKey.wasPressedThisFrame) { night = !night; Toast(night ? "Night" : "Day"); }
        if (k.wKey.wasPressedThisFrame) { whiteBalance = (WhiteBalanceMode)(((int)whiteBalance + 1) % 5); Toast("White balance: " + WhiteBalanceName()); }
        if (k.fKey.wasPressedThisFrame)
        {
            focusMode = focusMode == FocusMode.Subject ? FocusMode.Background : FocusMode.Subject;
            Toast(FocusName());
        }
        if (k.eKey.wasPressedThisFrame)
        {
            effectsOn = !effectsOn;
            dof.active = bloom.active = flare.active = blur.active = grain.active = vignette.active = effectsOn;
            Toast(effectsOn ? "Camera effects on" : "Camera effects off (compare)");
        }

        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            Vector2 position = mouse.position.ReadValue();
            float scale = GuiScale();
            var guiPoint = new Vector2(position.x / scale, (Screen.height - position.y) / scale);
            bool overHelp = hud == HudLevel.Full && HelpRect.Contains(guiPoint);
            if (!overHelp && Physics.Raycast(cam.ScreenPointToRay(position), out var hit, 500))
            {
                focusPoint = hit.point;
                focusMode = FocusMode.Point;
                Toast($"Focus {PlaneDistance(hit.point):0.0} m");
            }
        }
    }

    private static float Step(float[] stops, float value, int direction)
    {
        int nearest = 0;
        for (int i = 1; i < stops.Length; i++)
            if (Mathf.Abs(Mathf.Log(stops[i] / value)) < Mathf.Abs(Mathf.Log(stops[nearest] / value))) nearest = i;
        return stops[Mathf.Clamp(nearest + direction, 0, stops.Length - 1)];
    }

    private void UpdateLighting()
    {
        // Night: sky light drops ~13 stops (EV 15 -> EV 2), leaving the lantern (~EV 6) as the dominant light.
        float daylight = night ? .00012f : 1f;
        if (sunlight != null) sunlight.enabled = sunOn && !night;
        RenderSettings.ambientProbe = dayAmbient * daylight;
        // Trilight ambient is rebuilt from these colours, and the sky reflection lights glossy surfaces.
        RenderSettings.ambientSkyColor = daySkyColor * daylight;
        RenderSettings.ambientEquatorColor = dayEquatorColor * daylight;
        RenderSettings.ambientGroundColor = dayGroundColor * daylight;
        RenderSettings.reflectionIntensity = dayReflection * daylight;
        // The lantern is a night practical; by day a glowing ball in the grass only clutters the frame.
        if (lantern != null) lantern.gameObject.SetActive(night);
        // The procedural sky does not dim far enough for a 10-stop exposure jump; use a dark night sky.
        cam.clearFlags = night ? CameraClearFlags.SolidColor : dayClearFlags;
        cam.backgroundColor = new Color(.35f, .45f, .8f) * .00005f;
        RenderSettings.fogColor = dayFog * daylight;
        if (sky != null && sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", daySkyExposure * daylight);
        if (skyFill != null) skyFill.intensity = dayFill * daylight;
    }

    private void UpdateFocus()
    {
        float target = focusMode switch
        {
            FocusMode.Subject => PlaneDistance(SubjectCenter()),
            FocusMode.Background => Mathf.Max(backgroundFocus, PlaneDistance(SubjectCenter()) * 2.2f),
            FocusMode.CenterAF => Physics.Raycast(cam.ViewportPointToRay(new Vector3(.5f, .5f)), out var hit, 500)
                ? PlaneDistance(hit.point) : 60f,
            _ => PlaneDistance(focusPoint),
        };
        // A focus pull, not a snap: the lens racks focus over a fraction of a second.
        focusDistance = Mathf.Lerp(focusDistance, Mathf.Max(.1f, target), 1 - Mathf.Exp(-5 * Time.unscaledDeltaTime));
        focal = Mathf.Lerp(focal, focalTarget, 1 - Mathf.Exp(-6 * Time.unscaledDeltaTime));
    }

    private void UpdateExposure()
    {
        if (!calibrated && meter.Readings >= 10 && meter.LogAverage > -12)
        {
            meteredGrey = meter.LogAverage; // authored daylight look = correctly exposed
            calibrated = true;
            adaptedEv = 0;
            Preset(0); // calibrated on the authored shot; now open on the composed portrait
        }
        if (!calibrated) { appliedEv = 0; return; }

        // Exposure (EV) the meter asks for, relative to the authored daylight look.
        neededEv = meteredGrey - meter.LogAverage + compensation;
        float rate = neededEv < adaptedEv ? adaptToBright : adaptToDark;
        adaptedEv = Mathf.Lerp(adaptedEv, neededEv, 1 - Mathf.Exp(-rate * Time.unscaledDeltaTime));

        float ev100 = calibration - adaptedEv; // the scene brightness the camera must expose for
        float pow = Mathf.Pow(2, ev100);
        ndStops = 0;
        switch (mode)
        {
            case ExposureMode.AperturePriority:
            {
                float t = aperture * aperture / pow;
                float autoIso = 100;
                if (t > slowestHandheldShutter)
                {
                    autoIso = Mathf.Min(maxAutoIso, 100 * t / slowestHandheldShutter);
                    t = aperture * aperture * 100 / (autoIso * pow);
                }
                shutter = Mathf.Clamp(t, 1 / 8000f, 1 / 2f);
                iso = autoIso;
                break;
            }
            case ExposureMode.ShutterPriority:
            {
                float n = Mathf.Sqrt(shutter * pow);
                if (n > 16) { ndStops = 2 * Mathf.Log(n / 16, 2); n = 16; } // too bright: screw on an ND filter
                float autoIso = 100;
                if (n < Apertures[0])
                {
                    n = Apertures[0];
                    autoIso = Mathf.Min(maxAutoIso, 100 * n * n / (shutter * pow));
                }
                aperture = Mathf.Clamp(n, Apertures[0], Apertures[^1]);
                iso = Mathf.Max(100, autoIso);
                break;
            }
        }
        appliedEv = calibration - Ev100(aperture, shutter, iso) - ndStops;
    }

    private static float Ev100(float n, float t, float isoValue) =>
        Mathf.Log(n * n / t, 2) - Mathf.Log(isoValue / 100, 2);

    private void UpdateWhiteBalance()
    {
        Color target = Color.white;
        switch (whiteBalance)
        {
            case WhiteBalanceMode.Auto:
            {
                // Gray world: assume the scene averages to neutral, scale channels to make it so.
                var c = meter.AverageColor;
                float l = (c.r + c.g + c.b) / 3;
                if (l > 1e-5f)
                    target = Color.Lerp(Color.white, new Color(l / Mathf.Max(c.r, 1e-5f), l / Mathf.Max(c.g, 1e-5f), l / Mathf.Max(c.b, 1e-5f)), .5f); // partial: full gray world would cancel the sunlight warmth
                break;
            }
            case WhiteBalanceMode.Daylight: target = Color.white; break; // the authored sunlit look
            case WhiteBalanceMode.Shade: target = GainFor(7500); break;
            case WhiteBalanceMode.Tungsten: target = GainFor(3200); break;
        }
        target /= .2126f * target.r + .7152f * target.g + .0722f * target.b; // keep brightness
        target.a = 1;
        whiteBalanceGain = Color.Lerp(whiteBalanceGain, target, 1 - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
    }

    private static Color GainFor(float kelvin)
    {
        // Relative to the 5500K daylight setting, which leaves the authored image untouched.
        var light = Mathf.CorrelatedColorTemperatureToRGB(kelvin);
        var white = Mathf.CorrelatedColorTemperatureToRGB(5500);
        return new Color(white.r / Mathf.Max(light.r, 1e-3f), white.g / Mathf.Max(light.g, 1e-3f), white.b / Mathf.Max(light.b, 1e-3f));
    }

    private void ApplyCamera()
    {
        cam.focalLength = focal;
        cam.aperture = aperture;
        cam.shutterSpeed = shutter;
        cam.iso = Mathf.RoundToInt(iso);
        cam.focusDistance = focusDistance;

        color.postExposure.value = appliedEv;
        color.colorFilter.value = whiteBalanceGain;
        // URP blooms before exposure is applied; HDRP blooms after. Move the threshold into exposed
        // space so a lamp that is dim by day still blooms once the camera has adapted to night.
        bloom.threshold.value = bloomThreshold * Mathf.Pow(2, -appliedEv);
        dof.focusDistance.value = focusDistance;
        dof.aperture.value = aperture;
        dof.focalLength.value = focal;
        // Wide-open lenses vignette more.
        vignette.intensity.value = .1f + .3f * Mathf.Clamp01((4 - aperture) / 2.6f);
        // Blur length = fraction of the frame interval the shutter is open (shutter angle).
        float frame = Mathf.Max(Time.smoothDeltaTime, 1 / 240f);
        blur.intensity.value = Mathf.Clamp01(shutter / frame);
        // Higher ISO = more amplified sensor noise.
        float gain = Mathf.Clamp01(Mathf.Log(iso / 100, 2) / 7);
        grain.intensity.value = .4f * gain * gain; // visible at high ISO, not overwhelming
    }

    // ---------------------------------------------------------------- presets

    private void Preset(int index)
    {
        presetName = PresetNames[index];
        focusMode = FocusMode.Subject;
        orbiting = false;
        night = false;
        sunOn = true;
        mode = ExposureMode.AperturePriority;
        meter.pattern = CameraLightMeter.Pattern.CenterWeighted;
        switch (index)
        {
            case 0: // eye-level portrait, subject on the left with room to look into, background melted
                aperture = 2f;
                Compose(-25, 6.5f, .05f, 70, .4f, .5f);
                break;
            case 1: // wide, a little higher, subject on the left third, rocks and hills in focus
                aperture = 11;
                Compose(15, 5.5f, .9f, 35, .38f, .42f);
                break;
            case 2: // low, sun in the upper right third, monkey backlit on the left third
                aperture = 11;
                meter.pattern = CameraLightMeter.Pattern.Average;
                ComposeIntoTheSun(18);
                break;
            case 3: // slow shutter while orbiting; an ND filter makes 1/15 s possible in daylight
                shutter = 1 / 15f;
                mode = ExposureMode.ShutterPriority;
                orbiting = true;
                Compose(0, 3.8f, .3f, 35, .5f, .47f);
                break;
            case 4: // night, the lantern is the only real light
                aperture = 1.8f;
                night = true;
                Compose(-25, 4.6f, .05f, 50, .4f, .5f);
                break;
        }
    }

    /// <summary>Place the camera around the subject and frame it at a chosen point of the image.</summary>
    /// <param name="azimuth">Degrees around the subject, relative to the authored camera.</param>
    /// <param name="vx">Where the subject sits horizontally in the frame (0 = left, 1 = right).</param>
    /// <param name="vy">Where the subject sits vertically in the frame (0 = bottom, 1 = top).</param>
    private void Compose(float azimuth, float distance, float height, float focalLength, float vx, float vy)
    {
        var center = SubjectCenter();
        var around = home.position - center;
        around.y = 0;
        var position = center + Quaternion.Euler(0, azimuth, 0) * around.normalized * distance;
        position.y = Mathf.Max(center.y + height, Ground(position) + .25f);

        FieldOfView(focalLength, out float hfov, out float vfov);
        float yaw = Mathf.Atan((.5f - vx) * 2 * Mathf.Tan(hfov * .5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
        float pitch = Mathf.Atan((.5f - vy) * 2 * Mathf.Tan(vfov * .5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
        var rotation = Quaternion.LookRotation(center - position) * Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-pitch, 0, 0);
        transform.SetPositionAndRotation(position, rotation);
        focalTarget = focalLength;
    }

    private void ComposeIntoTheSun(float focalLength)
    {
        if (sunlight == null) { Compose(0, 3.8f, .3f, focalLength, .5f, .5f); return; }
        var center = SubjectCenter();
        var toSun = -sunlight.transform.forward;
        var sunFlat = new Vector3(toSun.x, 0, toSun.z).normalized;
        float elevation = Mathf.Asin(Mathf.Clamp(toSun.y, -1, 1)) * Mathf.Rad2Deg;

        FieldOfView(focalLength, out float hfov, out float vfov);
        float tanH = Mathf.Tan(hfov * .5f * Mathf.Deg2Rad), tanV = Mathf.Tan(vfov * .5f * Mathf.Deg2Rad);
        float sunRight = Mathf.Atan((.67f - .5f) * 2 * tanH) * Mathf.Rad2Deg;   // sun on the right third
        float subjectLeft = Mathf.Atan((.5f - .36f) * 2 * tanH) * Mathf.Rad2Deg; // monkey on the left third
        float sunUp = Mathf.Atan((.8f - .5f) * 2 * tanV) * Mathf.Rad2Deg;       // sun high in the frame

        var toSubject = Quaternion.Euler(0, -(sunRight + subjectLeft), 0) * sunFlat;
        var position = center - toSubject * 2.6f;
        position.y = Mathf.Max(center.y - .25f, Ground(position) + .2f); // low, looking slightly up
        var axis = Quaternion.Euler(0, -sunRight, 0) * sunFlat;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(axis) * Quaternion.Euler(-(elevation - sunUp), 0, 0));
        focalTarget = focalLength;
    }

    private void FieldOfView(float focalLength, out float horizontal, out float vertical)
    {
        var sensor = cam.sensorSize;
        bool fitHorizontal = cam.gateFit == Camera.GateFitMode.Horizontal ||
            (cam.gateFit == Camera.GateFitMode.Fill && cam.aspect < sensor.x / sensor.y) ||
            (cam.gateFit == Camera.GateFitMode.Overscan && cam.aspect > sensor.x / sensor.y);
        if (fitHorizontal)
        {
            horizontal = Camera.FocalLengthToFieldOfView(focalLength, sensor.x);
            vertical = Camera.HorizontalToVerticalFieldOfView(horizontal, cam.aspect);
        }
        else
        {
            vertical = Camera.FocalLengthToFieldOfView(focalLength, sensor.y);
            horizontal = Camera.VerticalToHorizontalFieldOfView(vertical, cam.aspect);
        }
    }

    private static float Ground(Vector3 position)
    {
        var terrain = Terrain.activeTerrain;
        return terrain != null ? terrain.SampleHeight(position) + terrain.transform.position.y : position.y - 1;
    }

    private void ResetLab()
    {
        Preset(0);
        presetName = "Reset: authored shot";
        transform.SetPositionAndRotation(home.position, home.rotation);
        focalTarget = homeFocal;
        aperture = 2.8f;
        compensation = 0;
        whiteBalance = WhiteBalanceMode.Daylight;
        effectsOn = true;
        dof.active = bloom.active = flare.active = blur.active = grain.active = vignette.active = true;
    }

    // ---------------------------------------------------------------- helpers

    private Vector3 SubjectCenter()
    {
        if (subject == null) return transform.position + transform.forward * Mathf.Max(subjectFocus, 4);
        var renderers = subject.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return subject.position;
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return bounds.center;
    }

    private float PlaneDistance(Vector3 point) => Vector3.Dot(point - transform.position, transform.forward);

    private static float GuiScale() => Mathf.Max(1, Screen.height / 650f);

    // ---------------------------------------------------------------- viewfinder HUD

    private GUIStyle label, small, big;

    private void OnGUI()
    {
        if (color == null) return;
        label ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
        small ??= new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true };
        big ??= new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

        var previous = GUI.matrix;
        float scale = GuiScale();
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * previous;
        float w = Screen.width / scale, h = Screen.height / scale;

        if (hud != HudLevel.Clean)
        {
            DrawViewfinderBar(w, h);
        }
        if (hud == HudLevel.Full)
        {
            DrawHistogram(w);
            DrawHelp();
        }
        DrawToast(w);

        GUI.matrix = previous;
    }

    private void Toast(string message)
    {
        toast = message;
        toastTime = Time.unscaledTime;
    }

    private void DrawToast(float w)
    {
        float age = Time.unscaledTime - toastTime;
        if (string.IsNullOrEmpty(toast) || age > 1.6f) return;
        float alpha = Mathf.Clamp01((1.6f - age) / .4f);
        var rect = new Rect(w / 2 - 150, 18, 300, 28);
        Fill(rect, new Color(0, 0, 0, .55f * alpha));
        var old = GUI.color;
        GUI.color = new Color(1, 1, 1, alpha);
        GUI.Label(rect, toast, big);
        GUI.color = old;
    }

    private void DrawViewfinderBar(float w, float h)
    {
        bool full = hud == HudLevel.Full;
        float barHeight = full ? 58 : 32;
        Fill(new Rect(0, h - barHeight, w, barHeight), new Color(0, 0, 0, full ? .62f : .45f));

        string modeName = mode switch { ExposureMode.Manual => "M", ExposureMode.AperturePriority => "A", _ => "S" };
        string shutterText = shutter >= .3f ? $"{shutter:0.#}\"" : $"1/{Mathf.RoundToInt(1 / shutter)}";
        var cells = new System.Collections.Generic.List<string>
            { modeName, shutterText, $"f/{aperture:0.0}", $"ISO {Mathf.RoundToInt(iso)}", $"{focal:0}mm" };
        if (ndStops > .1f) cells.Add($"ND{Mathf.RoundToInt(Mathf.Pow(2, ndStops))}");
        // Only show what differs from the defaults, like a real viewfinder.
        if (full || Mathf.Abs(compensation) > .01f) cells.Add($"{(compensation >= 0 ? "+" : "")}{compensation:0.0} EV");
        if (full || whiteBalance != WhiteBalanceMode.Daylight) cells.Add(WhiteBalanceName());
        if (full) cells.Add($"focus {focusDistance:0.0} m");

        float meterW = full ? 260 : 150;
        float cell = Mathf.Min(full ? 120 : 84, (w - meterW - 60) / cells.Count);
        float rowY = h - barHeight + 4;
        for (int i = 0; i < cells.Count; i++)
            GUI.Label(new Rect(12 + i * cell, rowY, cell, 24), cells[i], big);

        // Exposure meter scale, like the one in a camera viewfinder: −3 … +3 stops.
        float meterX = w - meterW - 20, meterY = full ? h - 50 : h - 30;
        Fill(new Rect(meterX + 6, meterY + 16, meterW - 12, 1), new Color(1, 1, 1, .8f));
        var tickStyle = new GUIStyle(small) { alignment = TextAnchor.UpperCenter };
        for (int s = -3; s <= 3; s++)
        {
            float tx = meterX + 6 + (s + 3) / 6f * (meterW - 12);
            Fill(new Rect(tx, meterY + 12, 1, s == 0 ? 10 : 5), new Color(1, 1, 1, .8f));
            if (full) GUI.Label(new Rect(tx - 15, meterY - 4, 30, 16), s > 0 ? "+" + s : s.ToString(), tickStyle);
        }
        float error = Mathf.Clamp(appliedEv - neededEv + compensation, -3.2f, 3.2f); // over/under vs. meter
        float x = meterX + 6 + (error + 3) / 6f * (meterW - 12);
        Fill(new Rect(x - 2, meterY + 19, 5, 7), Mathf.Abs(error) > .34f ? new Color(1, .45f, .3f) : new Color(.5f, 1, .5f));

        if (!full) return;
        string state = mode == ExposureMode.Manual ? "manual: you set the exposure" :
            Mathf.Abs(adaptedEv - neededEv) > .15f ? "<color=#ffd27a>adapting…</color>" : "auto exposure locked";
        string meterName = meter.pattern switch
        {
            CameraLightMeter.Pattern.Average => "average", CameraLightMeter.Pattern.CenterWeighted => "center-weighted", _ => "spot",
        };
        GUI.Label(new Rect(12, h - 28, w - 300, 22),
            $"<color=#bbbbbb>{presetName}   ·   meter: {meterName}   ·   {state}   ·   scene {calibration - adaptedEv:0.0} EV100   ·   " +
            $"{(night ? "night" : sunOn ? "sun on" : "sun off")}{(lantern != null && lantern.gameObject.activeSelf ? " + lantern" : "")}</color>", small);
        GUI.Label(new Rect(meterX, meterY + 26, meterW, 18),
            $"<color=#bbbbbb>exposure applied {appliedEv:+0.00;-0.00;0.00} EV</color>", small);
    }

    private string WhiteBalanceName() => whiteBalance switch
    {
        WhiteBalanceMode.Auto => "AWB", WhiteBalanceMode.Daylight => "Daylight 5500K",
        WhiteBalanceMode.Shade => "Shade 7500K", WhiteBalanceMode.Tungsten => "Tungsten 3200K", _ => "WB off",
    };

    private string FocusName() => focusMode switch
    {
        FocusMode.Subject => "Focus: subject", FocusMode.Background => "Focus: background",
        FocusMode.CenterAF => "Focus: continuous AF center", _ => "Focus: clicked point",
    };

    private void DrawHistogram(float w)
    {
        var box = new Rect(w - 232, 12, 220, 90);
        Fill(box, new Color(0, 0, 0, .55f));
        GUI.Label(new Rect(box.x + 6, box.y + 2, 200, 16), "<color=#cccccc>histogram (after exposure)</color>", small);
        var plot = new Rect(box.x + 6, box.y + 20, box.width - 12, box.height - 26);
        // Display range: 6 stops under to 4 stops over middle grey.
        const float lo = -6, hi = 4;
        Fill(new Rect(plot.x + (2.5f - lo) / (hi - lo) * plot.width, plot.y, plot.xMax - (plot.x + (2.5f - lo) / (hi - lo) * plot.width), plot.height),
            new Color(1, .3f, .2f, .18f)); // clipping zone of the display
        float binWidth = (CameraLightMeter.HistogramMax - CameraLightMeter.HistogramMin) / CameraLightMeter.Bins;
        for (int i = 0; i < CameraLightMeter.Bins; i++)
        {
            float log = CameraLightMeter.HistogramMin + (i + .5f) * binWidth;
            float relative = log + appliedEv - meteredGrey;
            if (relative < lo || relative > hi) continue;
            float x = plot.x + (relative - lo) / (hi - lo) * plot.width;
            float height = meter.histogram[i] * plot.height;
            Fill(new Rect(x, plot.yMax - height, Mathf.Max(1.5f, plot.width / (hi - lo) * binWidth), height), new Color(1, 1, 1, .8f));
        }
        Fill(new Rect(plot.x + (0 - lo) / (hi - lo) * plot.width, plot.y, 1, plot.height), new Color(.5f, 1, .5f, .7f));
    }

    /// <summary>Saves the frame as it is on screen (HUD included, press H for a clean one) to Pictorial/.</summary>
    private void SaveShot()
    {
        var folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Pictorial"));
        System.IO.Directory.CreateDirectory(folder);
        string name = "CameraLab_" + presetName.Split(' ')[0] + "_" + System.DateTime.Now.ToString("HHmmss") + ".png";
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, name));
        Debug.Log("[Camera Lab] Saved Pictorial/" + name);
    }

    private void DrawHelp()
    {
        Fill(HelpRect, new Color(0, 0, 0, .6f));
        GUILayout.BeginArea(new Rect(HelpRect.x + 10, HelpRect.y + 6, HelpRect.width - 20, HelpRect.height - 10));
        GUILayout.Label("<b>Camera Lab</b>", label);
        GUILayout.Label("<b>1–5</b>  shot presets\n" +
                        "<b>↑ ↓</b>  aperture   <b>← →</b>  shutter\n" +
                        "<b>F</b> / <b>click</b>  focus\n" +
                        "<b>L</b>  sun on/off   <b>N</b>  day/night\n" +
                        "<b>W</b>  white balance\n" +
                        "<b>E</b>  effects on/off (compare)\n" +
                        "<b>H</b>  HUD   <b>R</b>  reset   <b>P</b>  save PNG", label);
        GUILayout.EndArea();
    }

    private static void Fill(Rect rect, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
