# ADR 006: User-supplied texture packs

## Decision

Use the project-owned, directory-based
[texture pack format](../../game-design/rulesets/voxel_texture_pack_format.md).
Resolve packs locally. Never transmit pack contents or texture selection to
peers. That boundary avoids redistributing player-supplied art and lets each
device choose what it draws.

Persist the requested token and render the effective selection. Preserve a
`pack:<id>` token through fallback and autosave so reinstalling a missing
pack restores the original choice.

Composite partial packs over a shipped atlas. Use sRGB readback rather than
making every shipped atlas readable. Preserve edge padding and alpha coverage
in the generated mipmaps. Keep UVs independent of the active atlas scale so
switching textures does not remesh chunks. The compositor owns and disposes
its generated textures.
