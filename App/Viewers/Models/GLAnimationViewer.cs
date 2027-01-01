using System.Diagnostics;
using System.IO;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for the bones of an animation clip, which plays, or of a skeleton in its bind pose.</summary>
internal sealed class GLAnimationViewer : GLSingleNodeViewer
{
    private readonly Resource File;

    /// <summary>Clip of <see cref="File"/> and its secondary ones, each for another skeleton. Empty for a skeleton file.</summary>
    private readonly AnimationClip[] Clips;

    /// <summary>Index of the chosen clip, published as <see cref="ChosenClip"/>.</summary>
    private int ClipIndex;

    /// <summary>Controller of the shown skeleton, set by the load.</summary>
    private AnimationController Controller = null!;

    /// <summary>Node of the shown skeleton, set by the load.</summary>
    private SkeletonSceneNode Node = null!;

    /// <summary>Names of the skeletons of all clips, without folder and extension. Empty for a skeleton file.</summary>
    public string[] SkeletonNames { get; }

    /// <summary>Index in <see cref="SkeletonNames"/>.</summary>
    public ViewerValue<int> ChosenClip { get; }

    /// <summary>Playback of the chosen clip, or null for a skeleton file. Set by the load.</summary>
    public AnimationPlayback? Playback { get; private set; }

    /// <summary>Root motion of the chosen clip, or null for a skeleton file. Set by the load.</summary>
    public ModelRootMotion? RootMotion { get; private set; }

    protected override bool ShowsGrid => false;

    protected override Vector3? StartDirection => new(-1f, -1f, -1f);

    public override bool HasSound => true;

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="file">Clip or skeleton, which stays open until the viewer has ended.</param>
    public GLAnimationViewer(ViewerSetup setup, Resource file) : base(setup)
    {
        File = file;
        Clips = file.DataBlock is AnimationClip clip ? [clip, .. clip.SecondaryAnimations] : [];
        SkeletonNames = Array.ConvertAll(Clips, static clip => Path.GetFileNameWithoutExtension(clip.SkeletonName));
        ChosenClip = Value(() => ClipIndex, ChooseClip);
        ViewportInput.HasTabKey = false;
    }

    protected override void PreSceneLoad()
    {
        base.PreSceneLoad();

        // The lines and names are made for a dark background
        Renderer.BaseBackground!.IsLight = false;
    }

    protected override void LoadScene()
    {
        AddBloom();

        if (Clips.Length == 0)
        {
            AddSkeleton(GetSkeleton(File));
            return;
        }

        AddSkeleton(LoadSkeleton(Clips[ClipIndex]));
        Playback = new AnimationPlayback(Values, Controller);
        RootMotion = new ModelRootMotion(Values, Input, Controller, [Node]);
    }

    /// <summary>Starts the clip after the hidden frame of the load, which would move it on.</summary>
    protected override void OnLoaded()
    {
        if (Clips.Length > 0)
        {
            PlayClip();
        }
    }

    private static Skeleton GetSkeleton(Resource file) => Skeleton.FromSkeletonData(((BinaryKV3)file.DataBlock!).Data);

    private Skeleton LoadSkeleton(AnimationClip clip)
    {
        var file = RendererContext.FileLoader.LoadFileCompiled(clip.SkeletonName) ?? throw LinkedFile.CreateMissingError(clip.SkeletonName);
        return GetSkeleton(file);
    }

    private void AddSkeleton(Skeleton skeleton)
    {
        Controller = new AnimationController(skeleton, [], []) { Sound = RendererContext.Sound };
        Node = new SkeletonSceneNode(Scene, Controller.Pose, skeleton) { ShowBones = true };
        Scene.Add(Node, dynamic: true);

        // The camera starts at the bounds of the bind pose
        Node.Update(new Scene.UpdateContext
        {
            TextRenderer = TextRenderer,
            Timestep = 0f,
            Camera = Renderer.Camera,
        });
    }

    /// <summary>Plays another clip on its skeleton from the first frame. Pause and speed stay.</summary>
    /// <param name="index">Index in <see cref="Clips"/>.</param>
    private void ChooseClip(int index)
    {
        Debug.Assert(Playback != null);
        Debug.Assert(RootMotion != null);

        ClipIndex = index;

        // Before the old skeleton goes, which stays when this one is missing
        var skeleton = LoadSkeleton(Clips[index]);

        Scene.Remove(Node, dynamic: true);
        Node.Delete();

        AddSkeleton(skeleton);
        Playback.SetController(Controller);
        RootMotion.SetController(Controller, [Node]);
        PlayClip();
    }

    private void PlayClip()
    {
        Debug.Assert(RootMotion != null);

        var animation = new ClipAnimation(Clips[ClipIndex]);
        Controller.SetAnimation(animation);
        RootMotion.Restart(isOn: animation.HasMovementData());
    }

    protected override void OnUpdate(float frameTime)
    {
        // Before the input, which applies the moved camera to this frame
        RootMotion?.Update();

        base.OnUpdate(frameTime);
    }

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        Controller.Update(frameTime);
        base.OnPaint(frameTime, target);
    }
}
