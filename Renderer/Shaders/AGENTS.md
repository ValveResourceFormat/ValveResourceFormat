# Bento shaders

A `.bento` file is a renderer shader in the Bento language, compiled at runtime through the shokado shim in `Renderer/Native/shokado_shim`. It is looked up like a `.slang` shader, as described under Shader Pipeline in the root AGENTS.md.

## Layout

- One file per shader, with stages from its `[[stage(.Vertex)]] vertex_main` and `[[stage(.Fragment)]] fragment_main` entries. Shared code lives in `common/<name>.bento` modules, imported by module name.
- Combos are the fields of `feature Combo`, named as the game combo, with a `domain` for ranges above 1. Select code with `const if`; inside a function with texture or sampler parameters, use a runtime `if`.
- Declare every binding a variant may read. Bindings a variant does not read drop out of its SPIR-V.
- The loader generates these modules, imported like files:
  - `vertex_attributes`: a location per `[[attribute]]` name.
  - `buffer_slots`: the `ReservedBufferSlots` bindings.
  - `texture_slots`: a texture unit per sampler name, reserved slots first.
  - `render_modes`: a `renderMode_<Name>` id per render mode.
- Constant blocks are `[[layout(.Std140)]]` structs. Material uniforms are members of the block bound at `buffer_slots::Globals`, matched by name.
- Vertex outputs and fragment inputs are separate structs; share fields with a `...Struct` spread. An entry has at most 16 outputs, position included. Interpolation is `interpolate(.Flat)` or `interpolate(.Smooth, .Centroid)`.

## Annotations

A trailing `//` comment on a member, combo or texture holds what Bento cannot declare:

- `Default(value)`: the default of a uniform or combo, which is otherwise 0.
- `SrgbRead(true)`: converted from sRGB, on textures and on constant block members.
- `Sampler(UserConfig)` and `RepresentativeTexture`: as on GLSL samplers.
- `// IgnoreMaterialData` on a line of its own: the shader draws every material the same way, as the pragma does in GLSL.

## Code

- Pass constant blocks as `&constant T`, storage as `&storage T` and large structs as `&thread T`, or take `[M: Readable]` for any memory space. Never pass a large struct by value.
- Use `demote` for GLSL `discard` when derivatives follow, as `kill` returns early and its quad neighbours lose their derivatives; `kill` is fine as the last statement.
- `std::Vertex.instance` includes the base instance; subtract `base_instance` for the instance of the draw.
- When porting from GLSL, keep the math, constants, operation order and function names.

## Workarounds and upstream gaps

Remove a workaround when its upstream item lands. Issues are on shokado/shokado.

- Struct fields cannot be guarded by `requires`. A `R32_UINT` normal stream (`D_COMPRESSED_NORMALS_AND_TANGENTS` 2) is bound as four normalized bytes in `VertexArray.Prepare` and rebuilt in the shader; see the TODOs there.
- No arrays of textures and no feature-sized arrays: declare each texture and size arrays at the maximum.
- No debug names in the SPIR-V (#46): `SpirvNames.cs` names the interface variables, without which NVIDIA fails to link the stages.
- No reflection API (#44): the shim reads the IR for features, entries, attributes and reached textures.
- No user-declared attributes (#45): `Default`, `SrgbRead`, `Sampler` and `RepresentativeTexture` are comments read by `ShaderParser.Bento.cs`. Defaults stay comments, as Bento has no field defaults by design.
- `[[early_depth_test]]` is per entry, not per combo, so the csgo_complex overdraw mode counts fragments the depth test rejects.
- The generator gives every SPIR-V image `Depth` 0, even when read with `.compare`. NVIDIA takes a slow path in each draw that binds a comparison-enabled depth texture to such a sampler, so `SpirvDepthImages` retypes the samplers that are only read with `.compare` as depth images.
- One generate call per entry, each cloning the module (#47).
- Instantiate and generate errors have no source location (#42).
- Large structs passed by value are accepted but crash the NVIDIA GL compiler (#41).
- The output-limit error does not name the entry or the limit (#48).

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
