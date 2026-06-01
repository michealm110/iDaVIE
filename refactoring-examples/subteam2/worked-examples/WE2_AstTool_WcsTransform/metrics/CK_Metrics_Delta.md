# CK Metrics Delta — WE2: AstTool WCS Transform Boundary

**Scope:** `VolumeDataSet.GetFitsLengthsAst`, `VolumeDataSet.GetFitsCoordsAst`, `AstTool.Transform3D`/distance calls and the target WCS transform service/capability boundary.  
**Baseline:** legacy static `AstTool` plus native `ast_tool.cpp`.  
**Projected:** Unity-free C# service over `WCS_TRANSFORM.transform_points`.

## Class / Module Metrics

| Element | WMC | CBO | RFC | LCOM | Notes |
|---|---:|---:|---:|---:|---|
| `VolumeDataSet.GetFitsLengthsAst` before | 8 | contributes to large class | 8 | part of large mixed class | Unity `Vector3`, two transforms, four distance calls |
| `VolumeDataSet.GetFitsCoordsAst` before | 2 | contributes to large class | 2 | part of large mixed class | Application-level wrapper with Unity logging |
| `AstTool` before | 22 | 4 | 22 | 1.00 | Static P/Invoke facade for all AST operations |
| `ast_tool.cpp` before | ~32 | 8 | ~35 | 0.74 | Creation, transform, spectral, format, attributes, memory |
| `WcsCoordinateService` after | 5 | 2 | 8 | 0.00 | selection measurement plus pixel/world transform orchestration |
| `IWcsTransformCapability` after | 2 | 1 | 2 | n/a | Public testable boundary |
| `PrototypeWcsPluginApi` after | 2 | 2 | 4 | 0.00 | Adapter excerpt for ABI binding |
| Native `wcs_transform.c` target | 4-8 | 2 | 6-10 | ~0.05 | Batch transform module only |

## Maintainability Impact

| Assignment concern | Before | After |
|---|---|---|
| Modularity | WCS calls are part of `idavie_native` | WCS is an independently loadable capability |
| Analysability | `forward` flag and raw `IntPtr` obscure meaning | explicit `from_space` / `to_space` request |
| Modifiability | AST replacement affects callers and native exports | AST hidden behind `ast_adapter.c` |
| Testability | application wrapper includes Unity `Vector3`/logging; transform path requires native DLL and AST pointer | fake `IWcsTransformCapability` covers service tests |
| Reusability | `AstTool.cs` has no direct Unity dependency, but it is tied to the monolithic `idavie_native` facade | kernel service can be reused outside Unity |

## Threshold Check

| Metric | Assignment threshold | WE2 target |
|---|---:|---:|
| WMC | <= 20 domain | pass |
| CBO | <= 14 domain | pass |
| RFC | <= 50 | pass |
| LCOM | <= 0.5 | pass |

The numbers are projected from the worked code and the module split in `ST2_AstTool_WCS_Plugin_Design.md`; final metric dashboard values should be produced by the Quality Guild tooling.
