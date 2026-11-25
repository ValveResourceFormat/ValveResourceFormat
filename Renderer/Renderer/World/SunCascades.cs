namespace ValveResourceFormat.Renderer.World;

/// <summary>Sun shadow cascades fitted to a camera.</summary>
public sealed class SunCascades
{
    /// <summary>The most sun shadow cascades, the tightest first.</summary>
    public const int Count = 3;

    /// <summary>Gets the orthographic camera of each cascade.</summary>
    public Camera[] Cameras { get; } = CreateCameras();

    /// <summary>Gets the normalized direction sun light travels, away from the sun.</summary>
    public Vector3 CastDirection { get; private set; } = Vector3.UnitX;

    /// <summary>Gets the number of cascades in use after the last <see cref="Fit"/>.</summary>
    public int ActiveCount { get; private set; } = Count;

    /// <summary>Gets the depth bias applied to sun light shadows to reduce self-shadowing artifacts.</summary>
    public float ShadowBias { get; private set; } = 0.001f;

    // Depth extent, on each side of the eye, that sun shadow casters are culled within. The
    // rendered depth range is tightened to the collected casters by FitDepthRange.
    private const float CullDepthRange = 8192f;

    // How far each cascade's coverage square is shifted toward the view, as a fraction of its
    // half-extent. Keeps the camera comfortably inside the square while spending most of the
    // area on what is in front of it.
    private const float ForwardShiftFraction = 0.5f;

    // Cascade half-extents as fractions of the base coverage size, innermost first. The
    // outermost stays near the legacy single-map coverage, which was always generous; the
    // inner cascade spends its equal resolution on close-up density instead of area.
    private static readonly float[] ExtentFractions = [1f / 8f, 1f / 1.2f];

    // Three cascades double the base coverage, so the inner one stays as sharp as with two, a middle one
    // covers what lies between, and the outer one reaches twice as far
    private static readonly float[] ThreeCascadeExtentFractions = [1f / 16f, 1f / 4f, 1f / 1.2f];

    // Keeps the innermost cascade usable at low resolution settings, where the base
    // coverage is small enough that an eighth of it would hug the camera.
    private const float MinHalfExtent = 128f;

    // The most the shadow bias may cover, in world units. The bias is normalized depth, so a deep cascade, such as
    // one holding a 3D sky, would otherwise hide shadows close to the surface they fall on.
    private const float MaxWorldBias = 4f;

    // The shadow bias of a scene fitted to its bounds, in shadow map texels
    private const float SceneBoundsBiasTexels = 3f;

    // Depth margin around the bounding sphere of the scene, as a fraction of its radius
    private const float SceneBoundsDepthMargin = 0.1f;

    // Radius steps a scene fitted to its bounds snaps to, in world units
    private const float SceneBoundsQuantize = 8f;

    private readonly Vector3[] eyes = new Vector3[Count];
    private readonly float[] halfExtents = new float[Count];
    private readonly float[] cullDepthRanges = new float[Count];
    private readonly float[] biasOffsets = new float[Count];
    private bool fitsDepthToCasters;

    private static Camera[] CreateCameras()
    {
        var cameras = new Camera[Count];

        for (var i = 0; i < cameras.Length; i++)
        {
            cameras[i] = new Camera();
        }

        return cameras;
    }

    /// <summary>Fits the <see cref="Cameras"/> to a camera, with a depth range wide enough to cull casters in.</summary>
    /// <param name="scene">The scene the sun belongs to.</param>
    /// <param name="camera">The camera to fit to.</param>
    /// <param name="shadowMapSize">The shadow map resolution.</param>
    /// <param name="skyScale">The scale of a 3D sky that casts, which widens the cascades, or 1 for none.</param>
    /// <param name="cascadeCount">How many cascades to fit, 2 or 3.</param>
    public void Fit(Scene scene, Camera camera, float shadowMapSize, float skyScale, int cascadeCount)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(camera);

        var sun = scene.LightingInfo;

        // The uniform stores surface-to-sun; the frustum looks along the rays, away from the sun
        var toSun = sun.LightingData.SunDirection.AsVector3();
        var sunDir = MathUtils.SafeNormalize(-toSun, Vector3.UnitX, 0.0001f);

        cascadeCount = Math.Clamp(cascadeCount, 2, Count);
        var extentFractions = cascadeCount == 3 ? ThreeCascadeExtentFractions : ExtentFractions;

        var baseHalfExtent = Math.Max(shadowMapSize / 2.5f, 512f) * sun.SunLightShadowCoverageScale * (cascadeCount == 3 ? 2f : 1f);
        var bias = 0.001f;

        // Shift each coverage square toward the view. A caster shares its light-space footprint
        // with the shadow it casts, so area behind the view catches nothing the visible region
        // needs; casters toward the sun are captured along depth, not by the square.
        var forwardOnLightPlane = MathUtils.ProjectOntoPlane(camera.Forward, sunDir);

        fitsDepthToCasters = true;

        // When the whole scene fits into the first cascade, fit it directly and skip the rest
        var sceneBoundsMode = false;
        var sceneEye = Vector3.Zero;
        var sceneHalfExtent = 0f;
        var sceneFarPlane = 0f;
        var sceneNearPlaneExtend = 0f;

        if (sun.UseSceneBoundsForSunLightFrustum)
        {
            var staticBounds = scene.StaticSet.GetBounds().Union(scene.IndirectFragmentSet.GetBounds());
            var dynamicBounds = scene.DynamicSet.GetBounds();
            var sceneBounds = staticBounds.Union(dynamicBounds);
            var max = sceneBounds.Size.MaxComponent();

            if (max > 0 && max < shadowMapSize)
            {
                // The bounding sphere fits the scene whichever way the sun points, and rounding its radius up
                // keeps the fit from drifting with the bounds
                var radius = MathF.Ceiling(sceneBounds.Size.Length() / 2f / SceneBoundsQuantize) * SceneBoundsQuantize;

                // The eye sits at the sphere's edge toward the sun, with a margin of depth around it
                sceneNearPlaneExtend = radius * SceneBoundsDepthMargin;
                sceneEye = sceneBounds.Center - sunDir * radius;
                sceneHalfExtent = radius;
                sceneFarPlane = radius * (2f + SceneBoundsDepthMargin);

                // A fixed number of texels, normalized by the depth range, keeps the bias small on a small scene
                bias = SceneBoundsBiasTexels * 2f * radius / shadowMapSize / (sceneFarPlane + sceneNearPlaneExtend);
                sceneBoundsMode = true;
                fitsDepthToCasters = false;
            }
        }

        // A sun pointing straight down is parallel to world up and leaves no horizontal axis to snap against,
        // so the frame is built against the X axis instead
        var upReference = MathF.Abs(sunDir.Z) < 0.999f ? Vector3.UnitZ : Vector3.UnitX;
        var right = Vector3.Normalize(Vector3.Cross(sunDir, upReference));
        var up = Vector3.Cross(right, sunDir);

        // When the whole scene already fits into the first cascade, the wider ones add nothing
        var singleCascade = sceneBoundsMode;

        ActiveCount = singleCascade ? 1 : cascadeCount;

        for (var cascade = 0; cascade < Count; cascade++)
        {
            if (cascade >= ActiveCount)
            {
                // The shader falls through identical coordinates into the cleared outer layer,
                // which reads fully lit, matching the single-frustum edge fade.
                Cameras[cascade].CopyFrom(Cameras[cascade - 1]);
                biasOffsets[cascade] = biasOffsets[cascade - 1];
                continue;
            }

            float bbox;
            float farPlane;
            float nearPlaneExtend;
            Vector3 eye;

            if (sceneBoundsMode)
            {
                bbox = sceneHalfExtent;
                farPlane = sceneFarPlane;
                nearPlaneExtend = sceneNearPlaneExtend;
                eye = sceneEye;
            }
            else
            {
                // A 3D sky is seen magnified, so the cascades widen with skyScale. The outer one by half of skyScale
                // and the inner ones by 0.75 of its square root, which keeps their sharpness from drifting too far apart.
                var scale = MathF.Max(cascade == ActiveCount - 1 ? skyScale * 0.5f : MathF.Sqrt(skyScale) * 0.75f, 1f);

                bbox = MathF.Max(baseHalfExtent * extentFractions[cascade], MinHalfExtent) * scale;
                farPlane = CullDepthRange * scale;
                nearPlaneExtend = CullDepthRange * scale;
                eye = camera.Location + forwardOnLightPlane * (bbox * ForwardShiftFraction);
            }

            // Stabilize shadow map by snapping eye position to texel-sized increments in world space
            var texelWorldSize = (4.0f * bbox) / shadowMapSize;

            var eyeOffsetX = Vector3.Dot(eye, right);
            var eyeOffsetY = Vector3.Dot(eye, up);
            var eyeOffsetZ = Vector3.Dot(eye, sunDir);

            eyeOffsetX = MathF.Round(eyeOffsetX / texelWorldSize) * texelWorldSize;
            eyeOffsetY = MathF.Round(eyeOffsetY / texelWorldSize) * texelWorldSize;

            eye = right * eyeOffsetX + up * eyeOffsetY + sunDir * eyeOffsetZ;

            var view = Matrix4x4.CreateLookAt(eye, eye + sunDir, upReference);
            var projection = Matrix4x4.CreateOrthographicOffCenter(-bbox, bbox, -bbox, bbox, farPlane, -nearPlaneExtend);

            Cameras[cascade].SetViewProjection(view, projection);

            eyes[cascade] = eye;
            halfExtents[cascade] = bbox;
            cullDepthRanges[cascade] = farPlane;
            biasOffsets[cascade] = sceneBoundsMode ? 0f : BiasOffset(bias, farPlane + nearPlaneExtend);
        }

        ShadowBias = bias;
        CastDirection = sunDir;
    }

    /// <summary>Tightens the depth range of a cascade to the extent of its casters along <see cref="CastDirection"/>.</summary>
    public void FitDepthRange(int cascade, float casterMin, float casterMax)
    {
        // A tight range keeps the shadow bias small in world units, and receivers outside it clamp in the shader
        if (!fitsDepthToCasters || casterMin > casterMax)
        {
            return;
        }

        var eyeDepth = Vector3.Dot(eyes[cascade], CastDirection);

        // Quantized so the range holds still while casters move within it
        const float quantize = 64f;
        var cullDepthRange = cullDepthRanges[cascade];
        var depthMin = Math.Clamp(MathF.Floor((casterMin - eyeDepth) / quantize) * quantize, -cullDepthRange, cullDepthRange - quantize);
        var depthMax = Math.Clamp(MathF.Ceiling((casterMax - eyeDepth) / quantize) * quantize, depthMin + quantize, cullDepthRange);

        var bbox = halfExtents[cascade];
        var projection = Matrix4x4.CreateOrthographicOffCenter(-bbox, bbox, -bbox, bbox, depthMax, depthMin);

        var camera = Cameras[cascade];
        camera.SetViewProjection(camera.CameraViewMatrix, projection);

        biasOffsets[cascade] = BiasOffset(ShadowBias, depthMax - depthMin);
    }

    /// <summary>Gets the matrix from world space to the texture coordinates and depth a cascade is sampled with, which keeps <see cref="ShadowBias"/> within a few world units.</summary>
    public Matrix4x4 GetShadowMatrix(int cascade)
    {
        var worldToClip = Cameras[cascade].ViewProjectionMatrix * Matrix4x4.CreateTranslation(0f, 0f, biasOffsets[cascade]);

        return ShadowMapper.CreateShadowLookupMatrix(worldToClip, new Vector4(0.5f));
    }

    private static float BiasOffset(float bias, float depthRange) => MathF.Min(bias, MaxWorldBias / depthRange) - bias;
}
