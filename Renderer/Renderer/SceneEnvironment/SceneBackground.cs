
namespace ValveResourceFormat.Renderer.SceneEnvironment
{
    /// <summary>
    /// Default scene background with configurable solid or gradient rendering.
    /// </summary>
    public class SceneBackground : SceneSkybox2D
    {
        /// <summary>
        /// Gets or sets whether the background is light.
        /// </summary>
        public bool IsLight
        {
            get => Material.IntParams.GetValueOrDefault("g_bShowLightBackground") != 0;
            set => Material.IntParams["g_bShowLightBackground"] = value ? 1 : 0;
        }

        /// <summary>
        /// Gets or sets whether the background has a single color.
        /// </summary>
        public bool IsSolid
        {
            get => Material.IntParams.GetValueOrDefault("g_bShowSolidBackground") != 0;
            set => Material.IntParams["g_bShowSolidBackground"] = value ? 1 : 0;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SceneBackground"/> class using the background shader.
        /// </summary>
        /// <param name="scene">The scene this background belongs to.</param>
        public SceneBackground(Scene scene)
            : base(new RenderMaterial(scene.RendererContext.ShaderLoader.LoadShader("background")))
        {
        }

        /// <inheritdoc/>
        public override void Delete()
        {
            base.Delete();
            Material.Delete();
        }
    }
}
