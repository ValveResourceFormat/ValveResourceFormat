using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.Gameplay;
using ValveResourceFormat.Renderer.SceneNodes;

namespace ValveResourceFormat.Renderer.Input;

/// <summary>
/// Handles keyboard and mouse input for camera movement and orbit controls.
/// </summary>
public class UserInput
{
    private const float DefaultMoveSpeed = 250f; // WASD movement, per second
    private const float SceneCrossingTime = 8f; // Seconds to fly across the scene at its crossing speed
    private const float MinCrossingSpeed = 8f;
    private const float MaxCrossingSpeed = 4000f;
    private const float PanDistance = 1f / 6f; // World units for each pixel of the mouse with shift, at the default move speed
    private const float OrbitPanDistance = 1f / 120f; // Part of the orbit distance for each pixel of the mouse
    private const float Acceleration = 15f; // Acceleration multiplier
    private const float Deceleration = 20f; // Deceleration multiplier

    private const float SpeedStepFactor = 1.5f; // Each scroll notch
    private const float StartToSlowestRatio = 16f;
    private const float FastestToCrossingRatio = 4f;
    private float StartMoveSpeed;
    private int SpeedSteps;
    private int MinSpeedSteps;
    private int MaxSpeedSteps;

    // Turn of the wheel since the last whole notch, in notches
    private float WheelRest;

    /// <summary>Gets the free-flight speed, in world units per second.</summary>
    public float MoveSpeed => StartMoveSpeed * MathF.Pow(SpeedStepFactor, SpeedSteps);

    /// <summary>
    /// Lightweight camera state snapshot for smooth interpolation.
    /// </summary>
    public record struct CameraLite(Vector3 Location, float Pitch, float Yaw);

    private readonly Renderer Renderer;
    private float TransitionDuration = 1.5f;
    private float TransitionEndTime = -1f;
    private CameraLite StartingCamera;
    /// <summary>Gets the internal camera whose location and angles are updated by input processing.</summary>
    public Camera Camera { get; }
    /// <summary>Gets or sets the physics world used for orbit-target and player-movement ray traces.</summary>
    public PhysicsWorld? PhysicsWorld { get; set; }

    /// <summary>
    /// Gets or sets the entity world whose solid entities the player collides with, on top of
    /// <see cref="PhysicsWorld"/>. Brush entities move, so they are traced separately from the static world.
    /// </summary>
    public EntitySystem? EntitySystem { get; set; }

    private Vector3? _orbitTarget;
    private bool _forceUpdate = true;

    private bool following;
    private CameraLite followReturn;

    // Orbit controls
    /// <summary>Gets a value indicating whether the camera is currently in orbit mode.</summary>
    public bool OrbitMode => _orbitTarget != null;
    /// <summary>Gets or sets a value indicating whether orbit mode is always active regardless of the Alt key.</summary>
    public bool OrbitModeAlways { get; set; }
    /// <summary>Gets or sets an optional callback that provides a world-space orbit target point.</summary>
    public Func<Vector3?>? OrbitTargetProvider { get; set; }

    /// <summary>Something the camera can orbit in place of the point under the crosshair.</summary>
    internal readonly record struct OrbitFollow(bool Wanted, Vector3? Position);

    internal Func<OrbitFollow>? OrbitFollowProvider { get; set; }

    /// <summary>Gets or sets the world-space point the camera orbits around; setting this also updates <see cref="OrbitDistance"/>.</summary>
    public Vector3? OrbitTarget
    {
        get => _orbitTarget;
        set
        {
            _orbitTarget = value;
            OrbitDistance = Vector3.Distance(Camera.Location, value ?? Vector3.Zero);
        }
    }

    /// <summary>Gets the current distance from the camera to the orbit target.</summary>
    public float OrbitDistance { get; private set; }
    private const float MinOrbitDistance = 1f;
    private const float MaxOrbitDistance = 10000f;
    private const float OrbitZoomSpeed = 0.1f;

    /// <summary>
    /// Gets the <see cref="PlayerMovement"/> helper that processes WASD movement in walk mode.
    /// </summary>
    public PlayerMovement PlayerMovement { get; }

    /// <summary>Gets a value indicating whether the camera is in FPS walk mode rather than noclip free flight.</summary>
    public bool WalkMode { get; private set; }

    /// <summary>Gets a value indicating whether the camera is in noclip (free-flight) mode rather than FPS movement mode.</summary>
    public bool NoClip => !WalkMode;

    /// <summary>Gets whether the mouse turns the camera without a button held. Toggled with Z while no mouse button is held, off with escape.</summary>
    public bool MouseLook { get; internal set; }

    /// <summary>
    /// Gets whether to draw the walk mode crosshair. The viewmodel hides itself outside walk mode and while
    /// the camera is detached, so it decides. With no viewmodel it shows the entire time.
    /// </summary>
    public bool ShowCrosshair => Viewmodel?.ShowCrosshair ?? WalkMode;

    /// <summary>Buttons down as of this frame's sample. <see cref="PlayerMovement"/> copies them into its tick state.</summary>
    internal TrackedKeys Keys { get; private set; }

    private TrackedKeys PreviousKeys;
    /// <summary>Gets the current camera velocity in world units per second.</summary>
    public Vector3 Velocity { get; private set; }

    /// <summary>
    /// Force an input update on the next tick.
    /// </summary>
    public bool ForceUpdate { get => _forceUpdate || TransitionEndTime > Renderer.Uptime; set => _forceUpdate = value; }
    /// <summary>Gets or sets a value indicating whether mouse movement affects camera look direction.</summary>
    public bool EnableMouseLook { get; set; } = true;

    /// <summary>Gets or sets the mouse look sensitivity applied to pitch/yaw deltas.</summary>
    public float MouseSensitivity { get; set; } = 1f;

    private Vector2 MouseDelta2D;
    private Vector2 MouseDeltaPitchYaw;

    /// <summary>Gets or sets whether the viewport camera should have acceleration/deceleration when starting or stopping to move</summary>
    public bool SmoothCameraEnabled { get; set; } = true;
    /// <summary>
    /// Initializes a new <see cref="UserInput"/> attached to the given renderer.
    /// </summary>
    /// <param name="renderer">The renderer providing uptime and context for camera and physics setup.</param>
    public UserInput(Renderer renderer)
    {
        Renderer = renderer;
        Camera = new Camera(renderer.RendererContext.FieldOfView);
        PlayerMovement = new PlayerMovement(this, renderer.RendererContext);
        SetMoveSpeedRange(0f);
    }

    /// <summary>
    /// Checks if a key is currently being held down.
    /// </summary>
    public bool Holding(TrackedKeys key) => (Keys & key) != 0;

    /// <summary>
    /// Checks if a key was just pressed this frame (pressed now but not last frame).
    /// </summary>
    public bool Pressed(TrackedKeys key) => (Keys & ~PreviousKeys & key) != 0;

    /// <summary>
    /// Checks if a key was just released this frame (not pressed now but was pressed last frame).
    /// </summary>
    public bool Released(TrackedKeys key) => (PreviousKeys & ~Keys & key) != 0;

    private bool EscapeFreedMouse;

    private readonly Dictionary<TrackedKeys, float> lastKeyPressTimes = [];

    /// <summary>
    /// Checks if a key was pressed twice within a certain time interval.
    /// </summary>
    public bool PressedSuccessive(TrackedKeys key, float maxInterval)
    {
        if (Pressed(key))
        {
            var currentTime = Renderer.Uptime;
            if (lastKeyPressTimes.TryGetValue(key, out var lastPressTime) && currentTime - lastPressTime <= maxInterval)
            {
                lastKeyPressTimes.Remove(key);
                return true;
            }

            lastKeyPressTimes[key] = currentTime;
        }

        return false;
    }

    /// <summary>
    /// Processes one input frame: updates camera position/rotation based on keyboard and mouse input.
    /// </summary>
    /// <param name="deltaTime">Elapsed time in seconds since the last frame.</param>
    /// <param name="keyboardState">The current keyboard and mouse button state.</param>
    /// <param name="mouseDelta">Mouse movement delta in pixels since the last frame.</param>
    /// <param name="renderCamera">The camera to write the final interpolated result to.</param>
    public void Tick(float deltaTime, TrackedKeys keyboardState, Vector2 mouseDelta, Camera renderCamera)
    {
        Keys = keyboardState;
        ForceUpdate = false;

        if (!EnableMouseLook)
        {
            mouseDelta = new Vector2(0, 0);
        }

        MouseDelta2D = mouseDelta;
        Camera.RecalculateDirectionVectors();

        const float m_yaw = 0.022f;
        const float m_pitch = 0.022f;

        MouseDeltaPitchYaw = new(
            m_pitch * mouseDelta.Y,
            m_yaw * mouseDelta.X
        );

        var fovRatio = Renderer.RendererContext.FieldOfView / 90f;
        MouseDeltaPitchYaw *= fovRatio;
        MouseDeltaPitchYaw *= MouseSensitivity;
        MouseDeltaPitchYaw = Vector2.DegreesToRadians(MouseDeltaPitchYaw);

        if (!OrbitModeAlways)
        {
            if (!Holding(TrackedKeys.Alt))
            {
                OrbitTarget = null;

                if (Released(TrackedKeys.Alt))
                {
                    if (following)
                    {
                        Camera.Pitch = followReturn.Pitch;
                        Camera.Yaw = followReturn.Yaw;
                    }
                    else
                    {
                        PlayerMovement.Initialize = WalkMode;

                        if (WalkMode)
                        {
                            SettleCamera();
                        }
                    }
                }

                following = false;
            }
            else if (Pressed(TrackedKeys.Alt) && !TryFollowOrbit())
            {
                OrbitTarget = null;

                var traceResult = PhysicsWorld?.TraceRay(Camera.Location, Camera.Location + Camera.Forward * 10000f, CollisionGroup.Default);
                if (traceResult is { Hit: true, HitPosition: var hitPosition })
                {
                    OrbitTarget = hitPosition;
                }

                if (OrbitTarget == null && OrbitTargetProvider != null)
                {
                    OrbitTarget = OrbitTargetProvider();
                    if (OrbitTarget != null)
                    {
                        // the target might not be in front of the camera, so we need to transition
                        TransitionCamera();
                    }
                }
            }
        }

        if (Pressed(TrackedKeys.MouseLeftOrRight))
        {
            EscapeFreedMouse = false;
        }

        if (Pressed(TrackedKeys.X))
        {
            SetWalkMode(!WalkMode);
        }
        else if (WalkMode && Pressed(TrackedKeys.Escape))
        {
            if (EscapeFreedMouse)
            {
                SetWalkMode(false);
            }
            else
            {
                EscapeFreedMouse = true;
            }
        }

        // Z moves down while dragging to look, so it only toggles mouse look with the buttons up
        if (!WalkMode && Pressed(TrackedKeys.Z) && (keyboardState & TrackedKeys.MouseLeftOrRight) == 0)
        {
            MouseLook = !MouseLook;
        }
        else if (Pressed(TrackedKeys.Escape))
        {
            MouseLook = false;
        }

        Camera.Roll = 0f;

        if (following && OrbitTarget is { } followTarget)
        {
            HandleFollowOrbit(followTarget);
        }
        else if (OrbitMode)
        {
            HandleOrbitControls(deltaTime, keyboardState, WalkMode || MouseLook);
        }
        else if (NoClip)
        {
            HandleFreeFlightControls(deltaTime, keyboardState);
        }
        else
        {
            if (Viewmodel != null)
            {
                PlayerMovement.RunSpeed = Viewmodel.WeaponMaxSpeed;
            }

            PlayerMovement.ProcessMovement(Camera, deltaTime);

            Velocity = PlayerMovement.Velocity;
            Camera.Pitch += MouseDeltaPitchYaw.X;
            Camera.Yaw -= MouseDeltaPitchYaw.Y;
            Camera.ClampRotation();
        }

        Viewmodel?.ProcessInput(this, Renderer.Uptime);

        ApplyToRenderCamera(renderCamera);

        PreviousKeys = keyboardState;
    }

    private void ApplyToRenderCamera(Camera renderCamera)
    {
        var finalCamera = GetInterpolatedCamera();

        // Landing and firing punch the rendered view without touching the stored aim.
        var punch = PlayerMovement.ViewPunchDegrees;

        if (Viewmodel != null)
        {
            punch += Viewmodel.AimPunchServices.Punch * AimPunchServices.ViewScale;
        }

        renderCamera.SetLocationPitchYaw(
            finalCamera.Location,
            finalCamera.Pitch + float.DegreesToRadians(punch.X),
            finalCamera.Yaw + float.DegreesToRadians(punch.Y));
        renderCamera.ClampRotation();

        renderCamera.Roll = Camera.Roll;
    }

    /// <summary>
    /// Re-places a camera following a moving target, after the scene has stepped it.
    /// </summary>
    /// <param name="renderCamera">The camera the frame is drawn with.</param>
    public void LateUpdate(Camera renderCamera)
    {
        if (!following)
        {
            return;
        }

        if (OrbitFollowProvider?.Invoke().Position is { } position)
        {
            if (OrbitTarget == null)
            {
                AttachFollowOrbit(position);
            }
            else
            {
                _orbitTarget = position;
            }
        }

        if (OrbitTarget is { } target)
        {
            PlaceFollowOrbitCamera(target);
            ApplyToRenderCamera(renderCamera);
        }
    }

    private CameraLite CameraPositionAngles
        => new(Camera.Location, Camera.Pitch, Camera.Yaw);

    private ViewmodelSceneNode? Viewmodel { get; set; }

    /// <summary>
    /// Switches between walking as the player and flying the camera. Entering seeds the player from the
    /// camera on the next tick; leaving lifts the camera a little.
    /// </summary>
    /// <param name="walk">Whether to walk as the player.</param>
    public void SetWalkMode(bool walk)
    {
        if (WalkMode == walk)
        {
            return;
        }

        WalkMode = walk;
        PlayerMovement.Initialize = walk;

        if (walk)
        {
            // The body is about to be seeded from the camera, so the view has to stop trailing it first
            SettleCamera();
        }
        else
        {
            // Straight up in the world, not along the view, which tilts with pitch
            SaveCameraForTransition();
            Camera.Location += Vector3.UnitZ * 32f;
        }
    }

    /// <summary>
    /// Switches to noclip mode and begins a smooth camera transition from the current position.
    /// </summary>
    /// <param name="transitionDuration">Duration of the transition animation in seconds. Zero shows the camera where it is placed at once, cancelling a transition that is running.</param>
    /// <param name="exitWalkMode">Whether to leave walk mode; pass false to teleport the player instead.</param>
    public void SaveCameraForTransition(float transitionDuration = 1.5f, bool exitWalkMode = true)
    {
        if (!exitWalkMode && WalkMode)
        {
            // Teleport the player instead, without the transition lerping the view
            // behind physics that already moved.
            PlayerMovement.Initialize = true;
            return;
        }

        WalkMode = false;
        TransitionCamera(transitionDuration);
    }

    /// <summary>
    /// Moves the camera to look at <paramref name="bbox"/> from a spot with a clear line of sight, with a transition.
    /// </summary>
    /// <param name="bbox">Bounds to frame, in viewer world space.</param>
    public void FocusOnBounds(in AABB bbox)
    {
        var center = bbox.Center;

        var size = bbox.Size * 1.25f;

        // Frame the bounds as seen from the camera direction. Their longest axis would place a cable or
        // a trigger brush as far away as it is long. The minimum distance keeps something player
        // sized from filling the view with nothing around it to judge its size by.
        var framing = Camera.GetFramingDistance(size, -CameraPlacement.PreferredDirection(size));
        var distance = Math.Max(framing, 192f);
        var location = CameraPlacement.FindOrbitPosition(PhysicsWorld, center, distance, size);

        SaveCameraForTransition();
        Camera.SetLocation(location);
        Camera.LookAt(center);
    }

    /// <summary>
    /// Ends any camera transition where it has got to, so the view stops lagging behind the camera it is
    /// lerping towards.
    /// </summary>
    /// <remarks>
    /// When the player takes control, the camera is the player's eye position and the view no longer chases it.
    /// The body is seeded from the camera and drawn there, so a view still lerping in from behind would see
    /// the body appear in front of it. Adopting the pose the transition had reached, not its destination,
    /// keeps the player where the view was.
    /// </remarks>
    private void SettleCamera()
    {
        var view = GetInterpolatedCamera();

        Camera.SetLocationPitchYaw(view.Location, view.Pitch, view.Yaw);
        TransitionEndTime = -1f;
    }

    private void TransitionCamera(float transitionDuration = 1.5f)
    {
        // Speed from before the glide would carry the camera past its end
        Velocity = Vector3.Zero;

        if (transitionDuration <= 0f)
        {
            TransitionEndTime = -1f;

            // Without the mouse over the viewport nothing else ticks the input, and the render camera
            // would keep showing the pose the view was left at
            ForceUpdate = true;
            return;
        }

        StartingCamera = GetInterpolatedCamera();
        TransitionDuration = transitionDuration;
        TransitionEndTime = Renderer.Uptime + transitionDuration;
    }

    private CameraLite GetInterpolatedCamera()
    {
        if (TransitionEndTime < Renderer.Uptime)
        {
            return CameraPositionAngles;
        }

        var time = 1f - MathF.Pow((TransitionEndTime - Renderer.Uptime) / TransitionDuration, 5f); // easeOutQuint

        var location = Vector3.Lerp(StartingCamera.Location, Camera.Location, time);
        var pitch = MathUtils.LerpAngle(StartingCamera.Pitch, Camera.Pitch, time);
        var yaw = MathUtils.LerpAngle(StartingCamera.Yaw, Camera.Yaw, time);

        return new(location, pitch, yaw);
    }

    private const float FollowOrbitDistance = 64f;

    private bool TryFollowOrbit()
    {
        var follow = OrbitFollowProvider?.Invoke() ?? default;
        following = follow.Wanted;

        if (!following)
        {
            return false;
        }

        _orbitTarget = null;
        followReturn = CameraPositionAngles;

        if (follow.Position is { } position)
        {
            AttachFollowOrbit(position);
        }

        return true;
    }

    private void AttachFollowOrbit(Vector3 target)
    {
        _orbitTarget = target;
        OrbitDistance = FollowOrbitDistance;
    }

    private void HandleFollowOrbit(Vector3 target)
    {
        Camera.Yaw -= MouseDeltaPitchYaw.Y;
        Camera.Pitch += MouseDeltaPitchYaw.X;
        Camera.ClampRotation();

        PlaceFollowOrbitCamera(target);

        Velocity = Vector3.Zero;
    }

    private void PlaceFollowOrbitCamera(Vector3 target)
    {
        Camera.RecalculateDirectionVectors();
        Camera.Location = target - Camera.Forward * OrbitDistance;
    }

    private void HandleOrbitControls(float deltaTime, TrackedKeys keyboardState, bool mouseLook)
    {
        var previousCamera = CameraPositionAngles;

        if ((keyboardState & TrackedKeys.MouseRight) != 0)
        {
            var panOffset = Camera.Right * OrbitDistance * OrbitPanDistance * -MouseDelta2D.X;

            Camera.Location += panOffset;
            OrbitTarget += panOffset;
        }

        if ((keyboardState & TrackedKeys.MouseLeft) != 0 || mouseLook)
        {
            Camera.Yaw -= MouseDeltaPitchYaw.Y;
            Camera.Pitch += MouseDeltaPitchYaw.X;
            Camera.ClampRotation();
        }

        if ((keyboardState & TrackedKeys.W) != 0)
        {
            OrbitZoom(-deltaTime * 10);
        }

        if ((keyboardState & TrackedKeys.S) != 0)
        {
            OrbitZoom(deltaTime * 10);
        }

        Camera.RecalculateDirectionVectors();
        var forward = Camera.Forward;
        var target = OrbitTarget ?? Vector3.Zero;
        var newLocation = target - forward * OrbitDistance;

        Camera.Location = newLocation;

        var (clipped, clippedPos, clippedTime) = ClipOrbitMovement(previousCamera.Location, newLocation);
        if (clipped)
        {
            Camera.Location = clippedPos;
            // Yaw wraps, so the two ends can sit either side of the cut and a plain lerp would take the
            // long way round, whipping the camera half a turn
            Camera.Yaw = MathUtils.LerpAngle(previousCamera.Yaw, Camera.Yaw, clippedTime);
            Camera.Pitch = float.Lerp(previousCamera.Pitch, Camera.Pitch, clippedTime);

            var direction = clippedPos - target;
            OrbitDistance = direction.Length();
        }

        Velocity = Vector3.Zero;
    }

    private (bool Clipped, Vector3 ClipPosition, float ImpactTime) ClipOrbitMovement(Vector3 fromLocation, Vector3 toLocation)
    {
        const float minDistance = 8f;
        const float margin = 0.01f;

        if (PhysicsWorld != null)
        {
            var movementDelta = toLocation - fromLocation;
            var movementDistance = movementDelta.Length();

            if (movementDistance >= 0.001f)
            {
                var direction = Vector3.Normalize(movementDelta);

                var extendedRay = toLocation + direction * minDistance;
                var extendedDistance = movementDistance + minDistance;

                var traceResult = PhysicsWorld.TraceRay(fromLocation, extendedRay, CollisionGroup.Default);
                if (traceResult is { Hit: true, HitPosition: var hitPosition, Distance: var distance })
                {
                    return (true, hitPosition - (direction * (minDistance + margin)), distance / extendedDistance);
                }
            }
        }

        return (false, toLocation, 1f);
    }

    private void HandleFreeFlightControls(float deltaTime, TrackedKeys keyboardState)
    {
        if ((keyboardState & TrackedKeys.Shift) != 0)
        {
            // Camera truck and pedestal movement (blender calls this pan)
            var distance = PanDistance * (MoveSpeed / DefaultMoveSpeed);
            // Cross(worldUp, forward) is the camera's left, and unlike that cross it stays defined when
            // the camera looks straight down
            var screenRight = -Camera.Right;
            var screenUp = Vector3.Cross(Camera.Forward, screenRight);

            Camera.Location -= screenRight * distance * MouseDelta2D.X;
            Camera.Location -= screenUp * distance * MouseDelta2D.Y;
            return;
        }

        HandleKeyboardInput(deltaTime, keyboardState);

        Camera.Pitch += MouseDeltaPitchYaw.X;
        Camera.Yaw -= MouseDeltaPitchYaw.Y;
        Camera.ClampRotation();
    }

    /// <summary>
    /// Moves the camera by the specified amounts in camera space.
    /// </summary>
    public void MoveCamera(Vector3 delta, bool transition = false)
    {
        Camera.RecalculateDirectionVectors();

        var movement = Camera.Right * delta.X + Camera.Forward * delta.Y + Camera.Up * delta.Z;
        var newLocation = Camera.Location + movement;

        if (transition)
        {
            SaveCameraForTransition();
        }

        Camera.Location = newLocation;
    }

    /// <summary>
    /// Handles a mouse wheel event, adjusting orbit zoom or free-flight move speed.
    /// </summary>
    /// <param name="notches">Notches that the wheel turned, positive away from the user. Parts of a notch add up for the move speed.</param>
    /// <returns>The new orbit distance in orbit mode, or the new <see cref="MoveSpeed"/> in free-flight mode.</returns>
    public float OnMouseWheel(float notches)
    {
        if (OrbitMode)
        {
            OrbitZoom(-1.2f * notches);
            return OrbitDistance;
        }

        SpeedSteps = Math.Clamp(SpeedSteps + CountWheelNotches(ref WheelRest, notches), MinSpeedSteps, MaxSpeedSteps);

        return MoveSpeed;
    }

    /// <summary>Adds up the small turns of a touchpad or fine wheel to whole notches.</summary>
    /// <param name="rest">Turn of the wheel since the last whole notch. Dropped when the wheel turns the other way.</param>
    /// <param name="notches">Notches that the wheel turned, positive away from the user.</param>
    /// <returns>Number of whole notches since the last one, negative towards the user.</returns>
    internal static int CountWheelNotches(ref float rest, float notches)
    {
        var changedDirection = notches * rest < 0f;

        if (changedDirection)
        {
            rest = 0f;
        }

        rest += notches;
        var wholeNotches = (int)rest;
        rest -= wholeNotches;

        return wholeNotches;
    }

    /// <summary>
    /// Fits the free-flight speed to a scene of the given size. The start speed is the default speed, or the
    /// crossing speed when that is lower. Scrolling ranges from well below the start speed to well above the
    /// crossing speed.
    /// </summary>
    /// <param name="sceneSize">The extent of the scene in world units; non-finite or below one unit uses the default speed.</param>
    public void SetMoveSpeedRange(float sceneSize)
    {
        var crossingSpeed = DefaultMoveSpeed;

        if (float.IsFinite(sceneSize) && sceneSize >= 1f)
        {
            crossingSpeed = Math.Clamp(sceneSize / SceneCrossingTime, MinCrossingSpeed, MaxCrossingSpeed);
        }

        StartMoveSpeed = MathF.Min(DefaultMoveSpeed, crossingSpeed);
        SpeedSteps = 0;

        var slowest = StartMoveSpeed / StartToSlowestRatio;
        var fastest = MathF.Max(DefaultMoveSpeed, crossingSpeed) * FastestToCrossingRatio;

        MinSpeedSteps = (int)MathF.Ceiling(MathF.Log(slowest / StartMoveSpeed, SpeedStepFactor));
        MaxSpeedSteps = (int)MathF.Floor(MathF.Log(fastest / StartMoveSpeed, SpeedStepFactor));
    }

    private void HandleKeyboardInput(float deltaTime, TrackedKeys keyboardState)
    {
        var maxSpeed = MoveSpeed;
        var targetVelocity = Vector3.Zero;

        if ((keyboardState & TrackedKeys.W) != 0)
        {
            targetVelocity += Camera.Forward * maxSpeed;
        }

        if ((keyboardState & TrackedKeys.S) != 0)
        {
            targetVelocity -= Camera.Forward * maxSpeed;
        }

        if ((keyboardState & TrackedKeys.D) != 0)
        {
            targetVelocity += Camera.Right * maxSpeed;
        }

        if ((keyboardState & TrackedKeys.A) != 0)
        {
            targetVelocity -= Camera.Right * maxSpeed;
        }

        if ((keyboardState & TrackedKeys.MouseLeftOrRight) != 0)
        {
            if ((keyboardState & TrackedKeys.Z) != 0)
            {
                targetVelocity += new Vector3(0, 0, -maxSpeed);
            }

            if ((keyboardState & TrackedKeys.Q) != 0)
            {
                targetVelocity += new Vector3(0, 0, maxSpeed);
            }
        }

        // Holding several directions does not fly faster than one
        targetVelocity = MathUtils.ClampLength(targetVelocity, maxSpeed);

        // Apply acceleration or deceleration
        if (SmoothCameraEnabled)
        {
            var hasInput = targetVelocity.LengthSquared() > 0.01f;
            var smoothingFactor = hasInput ? Acceleration : Deceleration;
            Velocity = Vector3.Lerp(Velocity, targetVelocity, 1f - MathF.Exp(-smoothingFactor * deltaTime));
        }
        else
        {
            Velocity = targetVelocity;
        }

        Camera.Location += Velocity * deltaTime;
    }

    /// <summary>
    /// Adjusts the orbit distance by a relative delta and begins a short transition animation.
    /// Has no effect when not in orbit mode.
    /// </summary>
    /// <param name="delta">Fractional zoom delta; positive zooms out, negative zooms in.</param>
    public void OrbitZoom(float delta)
    {
        if (!OrbitMode)
        {
            return;
        }

        OrbitDistance *= 1f + delta * OrbitZoomSpeed;
        OrbitDistance = Math.Clamp(OrbitDistance, MinOrbitDistance, MaxOrbitDistance);
        TransitionCamera(transitionDuration: 0.5f);
    }

    /// <summary>
    /// Try and load a game viewmodel to display in walk mode.
    /// </summary>
    public bool TryLoadViewmodel(Scene scene, EntitySystem entitySystem)
    {
        Viewmodel = ViewmodelSceneNode.TryLoadCs2Viewmodel(scene, entitySystem);
        return Viewmodel != null;
    }
}
