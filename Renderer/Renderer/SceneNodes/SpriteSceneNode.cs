using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;
using PrimitiveType = OpenTK.Graphics.OpenGL.PrimitiveType;

namespace ValveResourceFormat.Renderer.SceneNodes
{
    /// <summary>A solid edge along the sides of a sprite, with the same width on the screen whatever the size of the sprite.</summary>
    /// <param name="Color">The color of the edge. Its alpha is alpha tested like the texture.</param>
    /// <param name="WidthPx">The width of the edge, in pixels.</param>
    internal readonly record struct SpriteBorder(Vector4 Color, float WidthPx);

    class SpriteSceneNode : SceneNode
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            [VertexAttribute(VertexSlot.Position)] public Vector3 Position;
            [VertexAttribute(VertexSlot.TexCoord)] public Vector2 TexCoord;
            [VertexAttribute(VertexSlot.Color)] public Color32 Color;

            /// <summary>The layout of this vertex, for creating vertex array objects.</summary>
            public static readonly VertexInputLayout InputLayout = VertexInputLayout.FromStruct<Vertex>();
        }

        private static readonly Vertex[] Vertices =
        [
            NewVertex(new(1.0f, -1.0f, 0.0f), new(1.0f, 1.0f)),
            NewVertex(new(1.0f, 1.0f, 0.0f), new(1.0f, 0.0f)),
            NewVertex(new(-1.0f, -1.0f, 0.0f), new(0.0f, 1.0f)),
            NewVertex(new(-1.0f, 1.0f, 0.0f), new(0.0f, 0.0f)),
        ];

        // The color is white, so a material shader that reads vCOLOR draws the sprite untinted
        private static Vertex NewVertex(Vector3 position, Vector2 texCoord) => new()
        {
            Position = position,
            TexCoord = texCoord,
            Color = Color32.White,
        };

        private readonly int vao;
        private readonly RenderMaterial material;
        private readonly float spriteSize;
        private readonly SpriteBorder? border;

        public override bool IsPointMarker => true;

        /// <summary>
        /// Gets whether the sprite is drawn over everything else, after the opaque scene and without being
        /// hidden by it, rather than among the opaque nodes.
        /// </summary>
        public bool IsDrawnOverScene
        {
            get;
            init
            {
                field = value;

                if (value)
                {
                    RenderPasses &= ~CustomRenderPasses.DepthOnly;
                }
            }
        }

        /// <summary>Gets the half width in world units, from the material unless set.</summary>
        public float Size
        {
            get => spriteSize;
            init => spriteSize = value;
        }

        /// <summary>Gets the half width in pixels approached up close, or 0 for no limit.</summary>
        public float MaxScreenSize { get; init; }

        /// <summary>Gets the distance in world units to move toward the camera, keeping the screen position.</summary>
        public float DepthOffset { get; init; }

        // Depth offset in the transform since the last update
        private Vector3 appliedDepthOffset;

        public SpriteSceneNode(Scene scene, RendererContext renderContext, Resource resource, Vector3 position, SpriteBorder? border = null)
            : base(scene)
        {
            var shaderArguments = scene.LightingInfo.CreateShaderArguments();

            if (border != null)
            {
                shaderArguments["D_BORDER"] = 1;
            }

            material = renderContext.MaterialLoader.LoadMaterial(resource, shaderArguments);
            this.border = border;

            // Forcefully clamp sprites so they don't render extra pixels on edges
            foreach (var texture in material.Textures.Values)
            {
                texture.SetWrapMode(RsTextureAddressMode.Clamp);
            }

            var label = $"{nameof(SpriteSceneNode)}: {System.IO.Path.GetFileName(resource.FileName)}";
            var vboHandle = GraphicsDevice.CreateBuffer<Vertex>(label, Vertices, BufferUsage.Static);

            vao = Vertex.InputLayout.CreateVertexArray(label, vboHandle);

            spriteSize = material.FloatParams.GetValueOrDefault("g_flUniformPointSize", 16);
            spriteSize /= 2f; // correct the scale to actually be 16x16

            LocalBoundingBox = new AABB(-Vector3.One, Vector3.One);
            Transform = Matrix4x4.CreateTranslation(position.X, position.Y, position.Z);

            RenderPasses |= CustomRenderPasses.DepthOnly;
        }

        public override void Update(Scene.UpdateContext context)
        {
            var camera = context.Camera;
            var position = Transform.Translation - appliedDepthOffset;

            appliedDepthOffset = Vector3.Zero;

            var toCamera = camera.Location - position;
            var distance = toCamera.Length();

            // Never past the camera, and none at zero distance to avoid NaN
            if (DepthOffset > 0f && distance > 0f)
            {
                appliedDepthOffset = toCamera / distance * MathF.Min(DepthOffset, distance * 0.5f);
            }

            position += appliedDepthOffset;

            var scale = spriteSize * PlacementScale;

            var depth = Vector3.Dot(position - camera.Location, camera.Forward);

            if (MaxScreenSize > 0f && depth > 0f && camera.WindowSize.Y > 0f)
            {
                var maxScale = MaxScreenSize * camera.GetWorldUnitsPerPixel(depth);

                // Soft limit, without a ratio that overflows at tiny depths
                scale = scale * maxScale / MathF.Sqrt(scale * scale + maxScale * maxScale);
            }

            Transform = Matrix4x4.CreateScale(scale)
                * camera.BillboardMatrix
                * Matrix4x4.CreateTranslation(position);
        }

        public override void Render(Scene.RenderContext context)
        {
            var drawPass = IsDrawnOverScene ? RenderPass.Translucent : RenderPass.Opaque;

            if (context.RenderPass != drawPass && context.RenderPass is not RenderPass.All and not RenderPass.DepthOnly)
            {
                return;
            }

            using var overScene = IsDrawnOverScene && context.RenderPass == drawPass
                ? GraphicsContext.RenderState.Scope(depthTest: false, depthWrite: false)
                : default;

            var renderShader = context.DepthOnlyShader?.WithAlphaTest(material.IsAlphaTest)
                ?? context.ReplacementShader?.WithAlphaTest(material.IsAlphaTest)
                ?? material.Shader;

            renderShader.Use();

            VertexArray.Bind(vao, renderShader);

            renderShader.SetUniform1("shaderId", material.Shader.NameHash);
            renderShader.SetUniform1("shaderProgramId", (uint)material.Shader.Program);

            material.Render(renderShader);

            if (border is { } edge && renderShader == material.Shader)
            {
                renderShader.SetUniform("g_vBorderColor", edge.Color);
                renderShader.SetUniform("g_flBorderWidthPx", edge.WidthPx);
            }

            GL.DrawArraysInstancedBaseInstance(PrimitiveType.TriangleStrip, 0, 4, 1, Id);

            material.PostRender();
        }
    }
}
