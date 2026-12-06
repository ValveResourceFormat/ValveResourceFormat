# Bento shaders

A `.bento` file is a renderer shader in the Bento language, compiled at runtime through the shokado shim in `Renderer/Native/shokado_shim`. It is looked up like a `.slang` shader, as described under Shader Pipeline in the root AGENTS.md.

## Layout

- One file per shader, with stages from its `[[stage(.Vertex)]] vertex_main` and `[[stage(.Fragment)]] fragment_main` entries. Shared code lives in `common/<name>.bento` modules, imported by module name.
- Storage images are `[[image(<unit>)]] name: [image; 2]f32`, bound with `GL.BindImageTexture` at that unit.
- Combos are the fields of `feature Combo`, named as the game combo, with a `domain` for ranges above 1. Select code with `const if`; inside a function with texture or sampler parameters, use a runtime `if`.
- Declare every binding a variant may read. Bindings a variant does not read drop out of its SPIR-V.
- The loader generates these modules, imported like files:
  - `vertex_attributes`: a location per `[[attribute]]` name.
  - `buffer_slots`: the `ReservedBufferSlots` bindings.
  - `texture_slots`: a texture unit per sampler name, reserved slots first.
  - `render_modes`: a `renderMode_<Name>` id per render mode.
- Constant blocks are `[[layout(.Std140)]]` structs. Material uniforms are members of the block bound at `buffer_slots::Globals`, matched by name. A shader with uniforms of its own nests `SurfaceConstants` as the first member of its block, whose nested members are read flat. A combo cannot share a name with a member.
- Shading features only some shaders ship (`F_CLOTH_SHADING`, `F_RETRO_REFLECTIVE`, `F_SUBSURFACE_SCATTERING`) are the combos of `shading_profile`; shared code reads them through its functions so other shaders compile it out.
- Vertex outputs and fragment inputs are separate structs; share fields with a `...Struct` spread. An entry has at most 16 outputs, position included. Interpolation is `interpolate(.Flat)` or `interpolate(.Smooth, .Centroid)`.

## Annotations

A trailing `//` comment on a member, combo or texture holds what Bento cannot declare:

- `Default(value)`: the default of a uniform or combo, which is otherwise 0.
- `SrgbRead(true)`: converted from sRGB, on textures and on constant block members.
- `Sampler(UserConfig)` and `RepresentativeTexture`: as on GLSL samplers.
- `// IgnoreMaterialData` on a line of its own: the shader draws every material the same way, as the pragma does in GLSL.

## Code

- Pass constant blocks as `&constant T`, storage as `&storage T` and large structs as `&thread T`, or take `[M: Readable]` for any memory space. Never pass a large struct by value.
- Textures cannot be stored in structs: a function that samples one takes it as a parameter, from every caller of the chain.
- Use `demote` for GLSL `discard` when derivatives follow, as `kill` returns early and its quad neighbours lose their derivatives; `kill` is fine as the last statement.
- `std::Vertex.instance` includes the base instance; subtract `base_instance` for the instance of the draw.
- Workgroup memory is a `workgroup` local of the entry. `std::barrier(.Workgroup, .Workgroup, std::ACQUIRE_RELEASE | std::WORKGROUP_MEMORY)` replaces `memoryBarrierShared(); barrier();`.
- A barrier needs workgroup uniform control flow: write `workgroup for` around a loop whose bound is uniform, and `thread if` for per-thread branches.
- Read a storage image by indexing, `image[layer][...pixel]` when layered; `std::atomic_load` on a texel can crash the NVIDIA GL compiler.
- When porting from GLSL, keep the math, constants, operation order and function names.

## Workarounds and upstream gaps

Remove a workaround when its upstream item lands. Issues are on shokado/shokado.

- Struct fields cannot be guarded by `requires`, so interface and shared struct fields exist in every variant:
  - A `R32_UINT` normal stream (`D_COMPRESSED_NORMALS_AND_TANGENTS` 2) is bound as four normalized bytes in `VertexArray.Prepare` and rebuilt in the shader; see the TODOs there.
  - `gaussian_bloom_blur` declares the dual source output (`[[color(0, 1)]]`) in every pass.
  - csgo_character writes its eye varyings in variants without `F_EYEBALLS`.
  - `MaterialProperties` carries the cloth, retro reflection and subsurface fields in every shader.
- A struct varying cannot be a stage interface field ("this binding cannot be of type"): the csgo_character eye frame travels as three `f32x4` locations and is rebuilt in the fragment shader.
- No arrays of textures (#12) and no feature-sized arrays: declare each texture and size arrays at the maximum.
- No debug names in the SPIR-V (#46): `SpirvNames.cs` names the interface variables, without which NVIDIA fails to link the stages.
- No reflection API (#44): the shim reads the IR for features, entries, attributes and reached textures.
- No user-declared attributes (#45): `Default`, `SrgbRead`, `Sampler` and `RepresentativeTexture` are comments read by `ShaderParser.Bento.cs`.
- `[[early_depth_test]]` is per entry, not per combo, so the csgo_complex overdraw mode counts fragments the depth test rejects, and the `basic_shape` variants without `D_OIT` test early too.
- No draw index (`gl_DrawID`) in `std::Vertex`: `picking_debug` stays GLSL for its Meshlets render mode.
- One generate call per entry, each cloning the module (#47).
- Instantiate and generate errors have no source location (#42).
- Storage images have no format annotation (PR #63): reads and writes use the `StorageImageReadWithoutFormat` and `StorageImageWriteWithoutFormat` capabilities in place of the `r32f` of the GLSL declarations.
- Large structs passed by value are accepted but crash the NVIDIA GL compiler (#41).

## Known differences and bugs

- Bento materials write the depth prepass with `depth_only_bento`, which takes its position from the `surface_vs` function the vertex shader uses; the GLSL `depth_only` positions differ in the last bit and fail the `Equal` depth test. Alpha tested materials and materials with vertex animation or render attribute overrides keep their own `S_MODE_DEPTH` variant.
- GL SPIR-V programs link slower than GLSL text on NVIDIA; the cost lands at link and grows with SPIR-V size.
- Optimized SPIR-V changes where NVIDIA fuses multiply-adds, so a few pixels can differ from the GLSL shader by rounding.

## Building and checking

- Build the shim from PowerShell, with the path of a shokado checkout:

```powershell
Renderer/Native/shokado_shim/build.bat <shokado checkout>
```

- Validate one shader with `dotnet run --project Misc/ShaderValidator -- <name>`.
- NVIDIA's GL shader disk cache ignores `__GL_SHADER_DISK_CACHE=0`; for cold link timings, change SPIR-V word 2 (the generator) on each run.
