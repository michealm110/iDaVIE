# Sub-team 2 Texture Hand-Off

## Purpose

Team 3 owns rendering and 3D texture management. Team 2 should not build `Texture3D` objects or define renderer internals. Our job is to deliver data in a shape that Team 3 can upload efficiently and predictably through the Team 1 plugin ABI v2 boundary.

This note captures the texture-related boundary that matters for the current plugin work:

- Team 1 ABI v2 defines the kernel-facing contract.
- Team 2 implements data plug-ins behind that contract.
- Team 3 consumes buffers and metadata and turns them into Unity textures.

## What Team 2 Provides

Team 2 should hand off:

- `idv_buffer_handle_t` outputs for image and mask data.
- `idv_buffer_info_t` metadata: scalar type, axis count, axis lengths, byte length, pointer.
- `idv_dataset_info_t` metadata: dataset kind, scalar type, part count, capability flags.
- Region requests and downsampled outputs with explicit coordinate conventions.
- Error states for unsupported scalar conversion, bounds violations, and format mismatch.

## What Team 2 Should Not Own

Team 2 should not:

- create Unity textures
- choose GPU upload paths
- manage texture lifetimes
- encode renderer-specific padding or normalization rules
- depend on `Texture3D`, `RenderTexture`, or other Unity rendering types in the ABI

## Questions Team 3 Must Answer

These are the texture decisions Team 2 still needs from Team 3:

- Which Unity texture formats are required for volume data and masks?
- What scalar types should be accepted without conversion?
- What axis ordering does the renderer expect?
- Are buffers required to be tightly packed, or can the renderer consume strided layouts?
- What are the maximum texture dimensions and budget assumptions?
- Should downsampling return renderer-ready buffers, or domain buffers that Team 3 converts later?
- How should streamed or partial cube loads be represented?
- Do masks and images need different normalization or alignment rules?

## Current Recommendation

Treat texture handling as a renderer-side concern, not a data-plug-in concern.

That means:

1. Team 2 stabilizes buffer shape and semantics through the ABI.
2. Team 3 confirms upload constraints and texture expectations.
3. Texture creation stays inside Team 3 or a rendering-adjacent manager.

## Practical Rule

If the question is "what bytes and metadata do we hand off?", Team 2 owns it.

If the question is "how does Unity turn that into a texture?", Team 3 owns it.
