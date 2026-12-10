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

        // Position and scale the bounds were last fitted to
        private Vector3 boundsPosition;
        private float boundsScale;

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

            // Forcefully clamp sprites so they do not render extra pixels on edges. Through the material address
            // modes rather than the texture, which the texture cache shares and a bindless handle freezes.
            material.IntParams["g_nTextureAddressModeU"] = (long)RsTextureAddressMode.Clamp;
            material.IntParams["g_nTextureAddressModeV"] = (long)RsTextureAddressMode.Clamp;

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
            var scale = spriteSize * PlacementScale;
            var position = Transform.Translation;
            var billboard = context.Camera.BillboardMatrix;

            // The camera rotation scaled and placed at the sprite, which is what scale * billboard * translation comes to
            SetTransformWithinBounds(new Matrix4x4(
                billboard.M11 * scale, billboard.M12 * scale, billboard.M13 * scale, 0f,
                billboard.M21 * scale, billboard.M22 * scale, billboard.M23 * scale, 0f,
                billboard.M31 * scale, billboard.M32 * scale, billboard.M33 * scale, 0f,
                position.X, position.Y, position.Z, 1f));

            if (position == boundsPosition && scale == boundsScale)
            {
                return;
            }

            // Holds the quad, whose corners are sqrt(2) from its center, however the camera turns
            boundsPosition = position;
            boundsScale = scale;
            BoundingBox = new AABB(position, scale * MathF.Sqrt(2f));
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
