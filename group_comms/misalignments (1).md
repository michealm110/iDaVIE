# iDaVIE Sub-Team Alignment — Misalignment Resolution Log

Companion to `global_model.md`. Records every cross-team conflict discovered while aligning the seven sub-team conceptual domain models against each other and against the project brief (`iDaVIE_Refactoring_Assignment_FINAL_1.pdf`).

## Methodology

This log follows `coordination.md`'s procedure: (1) detect domain overlap → assign single owner; (2) map dependencies to resolved owners; (3) classify residual interface misalignments per its four cases (derivable / split / missed / not-needed); (4) draft / align interfaces; (5) record every cross-team decision as an ADR-style entry.

Inputs aligned:
- `ST1_conceptual_model.md`, `ST2_conceptual_model.puml`, `ST3_conceptual_model.puml`, `ST4_conceptual_model.puml`, `ST5_conceptual_model.md` (+ `.puml`), `ST6_conceptual_model.puml`, `ST7_conceptual_model.md`.
- `ST5_refactoring_proposal.md`, `ST5_interface.md` for ST5 design decisions already accepted by the team.
- Brief §4 (mandatory architectural constraints: no cycles, no `UnityEngine` in domain code, interface-only public boundaries, semver plug-in ABI), §5 (team layout), §6.1–§6.7 (per-team work packages).
- Source spot-checks: `Assets/Scripts/VolumeData/Config.cs` (confirmed live), `Assets/Scripts/Tools/Delegates.cs` (28-line stub today), `Assets/Scripts/CatalogData/*` (point-cloud catalogue subsystem), no existing persistence subsystem.

## Sub-team shorthand

`ST1` Architecture & Micro-kernel · `ST2` Data I/O · `ST3` Rendering · `ST4` Interaction · `ST5` Feature System · `ST6` Desktop GUI · `ST7` Persistence.

## Entry schema

```
M-XX  Title
  Type:        Overlap | Interface misalignment | Missing component | Not-needed | Cyclic-risk
  Teams:       <claimants / parties>
  Symptom:     The conflict as it appeared in the source models.
  Resolution:  Who owns it post-alignment; how the dependency is rewired.
  Rationale:   Why this resolution, against the brief or code reality.
  Refs:        Source pointers (brief §, source file, model section).
  Status:      Resolved | Open (logged to integration risk register IR-NN)
```

---

## M-01  VolumeDataSet aggregate — three claimants

- **Type:** Overlap
- **Teams:** ST1 (claims as Domain Layer aggregate), ST2 (flags as open question; "not a primitive ST2 output"), ST3 (`.puml` note: "Reassigned to T3 ... Wraps T2 raw data into the domain aggregate consumed by all T3 runtime components").
- **Symptom:** Three teams place `VolumeDataSet` inside their own boundary in their respective conceptual models. ST1 acknowledges that raw voxel / mask / brush-history references are open. ST3 explicitly claims it.
- **Resolution:** **ST1 owns `VolumeDataSet`** as a plain-C# aggregate in the kernel Domain Layer. The raw voxel buffer, mask buffer, WCS frame, and source statistics held inside the aggregate are reached through ST1-declared port interfaces (`IRawVoxelAccess`, `IMaskEditState`, `IBrushStrokeHistory`, `IWcsMapping`, `IDataAnalysisPlugin`); ST2 realises every one of those ports (see M-04, M-05, M-06). ST3 *consumes* `IVolumeDataSet` (a new read-only interface exposed by ST1; see M-02) and does not own the aggregate.
- **Rationale:** Brief §6.3 names ST3's strategic role as "owner of the volume rendering layer ... with inward dependency on the volume domain model"; the domain model is therefore not inside ST3. Brief §6.1 names ST1 as "custodian of the architecture ... integration point". The kernel Domain Layer (§4.1) is the natural seat of a domain aggregate. The mandatory constraint that domain code must not transitively depend on `UnityEngine` (§4.2) rules out ST3's MonoBehaviour-ish home. ST2 self-flagged this as not its problem.
- **Refs:** Brief §4.1, §4.2 constraint 3, §6.1, §6.3, §6.5; `ST1_conceptual_model.md` §"Domain Layer"; `ST2_conceptual_model.puml` "Open ownership questions"; `ST3_conceptual_model.puml` "Reassigned to T3" note.
- **Status:** Resolved.

## M-02  Concrete `VolumeDataSet` referenced across boundaries

- **Type:** Interface misalignment (representation mismatch).
- **Teams:** ST1 (producer), ST3 / ST4 / ST6 / ST7 (consumers).
- **Symptom:** ST3's required interfaces reference `VolumeDataSet` by name; ST4's `IVolumeDataAccess` types `ActiveDataSet : VolumeDataSetRenderer` (also a concrete); ST6's panels read `RegionCube : Texture3D` etc. directly. ST1 itself exposes a public class with the full mutation surface (`PaintMask`, `Load`, `Unload`, `SetSubcube`).
- **Resolution:** ST1 introduces **`IVolumeDataSet`** — a read-only interface over the aggregate (dimensions, current subcube, header dictionary, stats / histogram view, axis-coord formatter, `Status`). The concrete `VolumeDataSet` becomes `internal sealed` inside ST1's assembly (parallels ST5's DD-5 approach). Cross-team consumers (ST3, ST4, ST5, ST6, ST7) hold `IVolumeDataSet`. Mutations are funneled through narrow command-style interfaces (`IVolumeLoader`, `IMaskMutationService`, etc. — see global_model.md §3).
- **Rationale:** Brief §4.2 constraint 4: "Every public API boundary between layers/components must be expressed as an interface". The current proposal already commits to that for ST5; ST1 must follow.
- **Refs:** Brief §4.2 constraint 4; `ST5_refactoring_proposal.md` DD-5.
- **Status:** Resolved.

## M-03  `VolumeDataSetRenderer` exposed by name to ST4

- **Type:** Interface misalignment (representation mismatch).
- **Teams:** ST3 (owner), ST4 (consumer).
- **Symptom:** ST4's `DataSetRegistry` types its list as `VolumeDataSetRenderer[]` and `IVolumeDataAccess.ActiveDataSet : VolumeDataSetRenderer`. ST3 owns the concrete (a MonoBehaviour) per brief §6.3.
- **Resolution:** ST4 stops referencing the concrete renderer. ST4 holds **`IVolumeRegistry`** (new, owned by ST1 — see M-19) for "what volumes are loaded / which is active". Where ST4 needs read state about *rendering* (e.g. `IsFullResolution`, projection mode, scaling type, vignette) it holds **`IRenderSettings`** (new, owned by ST3 — see M-09). The legacy `DataSetRegistry` class on `VolumeInputController` is removed; the dataset list lives on `IVolumeRegistry`.
- **Rationale:** Brief §6.3 keeps the renderer in ST3 and §4.2 mandates interface boundaries. ST4's stated need was "volume-loaded status, mask layer count, active dataset" — none of which actually require the renderer concrete; all are domain-level or render-settings-level state.
- **Refs:** Brief §4.2 constraint 4, §6.3, §6.4; `ST4_conceptual_model.puml` `IVolumeDataAccess`; `ST3_conceptual_model.puml` "Runtime Components".
- **Status:** Resolved.

## M-04  Mask buffer + mask edit service — split between ST1 / ST2 / ST4

- **Type:** Overlap + interface misalignment.
- **Teams:** ST1 (declares `IMaskEditState`, `IBrushStrokeHistory`), ST2 (owns "Mask buffer Int16 array"), ST4 (declares `IMaskMutationInterface` as an open ownership question; owns brush configuration).
- **Symptom:** Three teams describe pieces of the same mask-editing pipeline. ST4 explicitly flags the mutation interface as a Guild question. ST2's `FitsIO` service does "update mask voxels" (per its puml) but its conceptual model doesn't expose an edit service.
- **Resolution:**
  - **ST2** owns the *mask buffer* (Int16 array) and the *mask edit service* (apply paint stroke, undo / redo, save / load mask FITS file, mask-mode toggles). It realises ST1's `IMaskEditState`, `IBrushStrokeHistory`, and a new consolidated **`IMaskMutationService`** (rename of ST4's `IMaskMutationInterface`).
  - **ST1** declares the three port interfaces in the kernel Domain Layer; the concrete sits in ST2's plug-in.
  - **ST4** owns brush *configuration* (size, additive flag, sourceId, paint mode) — local to the input layer; it emits paint commands by calling `IMaskMutationService`. The legacy `VolumeDataSet.Mask` direct access is deleted.
  - **ST6** emits paint commands through the same `IMaskMutationService` from `DesktopPaintController` (polygon → voxel rasterisation happens on ST6's side, then a single mutation call carries the resulting voxel set into ST2).
- **Rationale:** The mask buffer is unmanaged memory allocated by CFITSIO via ST2's FITS reader — putting the editor anywhere else means smuggling that pointer out of ST2. Undo/redo needs voxel-level inversion of strokes, which is also ST2's data. ST4's flagged "open ownership question" gets a definite owner. Coordination §"interface alignment" case 1 applies: the missing-import (mask mutation surface) is derivable from a single team's domain (ST2) once declared.
- **Refs:** Brief §6.2, §6.4; `ST1_conceptual_model.md` §"Plug-in Contract Interfaces"; `ST4_conceptual_model.puml` `IMaskMutationInterface` open question; source `VolumeData/VolumeDataSet.cs` (legacy concrete).
- **Status:** Resolved.

## M-05  Raw voxel access port

- **Type:** Overlap (mild).
- **Teams:** ST1 (declares `IRawVoxelAccess`), ST2 (owns voxel buffer).
- **Symptom:** ST1's `VolumeDataSet` holds an `IRawVoxelAccess` reference; ST2's "Voxel buffer" is the underlying data. No one explicitly says who realises the port.
- **Resolution:** **ST2's `DataAnalysisPlugin`** realises `IRawVoxelAccess` (or a sibling adapter inside ST2's plug-in package). ST1 declares the contract.
- **Rationale:** Direct derivation case (coordination §"interface alignment"). The port shape matches ST2's existing buffer descriptor (IntPtr + dims + format + region offset).
- **Refs:** `ST1_conceptual_model.md` Class Detail; `ST2_conceptual_model.puml` "Pixel buffer descriptor".
- **Status:** Resolved.

## M-06  WCS coordinate transform — ST2 plug-in vs. ST5 port

- **Type:** Interface misalignment (multiple shapes for the same capability).
- **Teams:** ST2 (owns WCS transform service, declares signatures `pixel↔world`, bulk, alt-spectral, format, angular separation), ST5 (declares `ICoordinateTransformer` — a single `Transform(CartesianCoord)` method).
- **Symptom:** Two interface shapes for "transform from cube voxel space to world coordinates". ST1 also lists `IWcsPlugin` (full surface) and `IWcsMapping` (narrowed facade).
- **Resolution:** ST2's `WcsTransformPlugin` realises three interfaces simultaneously: `IWcsPlugin` (ST1, full ABI), `IWcsMapping` (ST1, narrow read facade), and `ICoordinateTransformer` (ST5, single-method). All three are kept — they are different sized windows onto the same underlying service. The Architecture Guild signs off on the registry of facades to prevent further splintering.
- **Rationale:** Coordination §"interface alignment" *split-the-dependency* clause. Each consumer's need is a strict subset of `IWcsPlugin`. Forcing every consumer to take the full plug-in interface would couple ST5 (which needs one method) to a 5-method surface, expanding RFC unnecessarily. Brief §4.2 constraint 1 (no SOLID violations without documented trade-off) — ISP is best served by keeping narrow facades.
- **Refs:** `ST5_interface.md` §2; `ST1_conceptual_model.md` `IWcsMapping` / `IWcsPlugin`; `ST2_conceptual_model.puml` "WCS transform service".
- **Status:** Resolved.

## M-07  Source statistics — same data, two interfaces

- **Type:** Interface misalignment.
- **Teams:** ST2 (owns "Source catalog: per-source voxel count / total / peak / centroid / W20"), ST5 (declares `ISourceStatsProvider` with `GetStatsForSource`, `GetAllStats`, `SourceStatsUpdated`).
- **Symptom:** ST2's provided surface lists the source catalogue; ST5's consumed surface lists the provider interface. Shapes match cleanly but ownership of the *interface declaration* must be pinned.
- **Resolution:** **ST5 owns the interface declaration** (`ISourceStatsProvider`) per `ST5_interface.md`. **ST2 realises** it inside `DataAnalysisPlugin` and owns the payload value types (`SourceStats`, `WorldCoord`) per M-21 (two-team-only types live with their producer). ST5 also acknowledges (DD-11) that the interface violates ISP and will be split later; that split is ST2's call once it owns the realisation.
- **Rationale:** Coordination §"interface alignment": the consumer drafted a fit-for-purpose shape; the producer implements. Brief §4.2 constraint 4. ST5 DD-11 is preserved verbatim.
- **Refs:** `ST5_interface.md` §2 + DD-11; `ST2_conceptual_model.puml` "Source catalog".
- **Status:** Resolved.

## M-08  Moment-map seam — ST3 GPU vs. ST5 use case

- **Type:** Interface misalignment (where to place the boundary).
- **Teams:** ST3 (owns `MomentMapRenderer`), ST5 (owns `IMomentMapService` use case; current proposal wraps ST3's MonoBehaviour inside `MomentMapServiceAdapter` *in ST5's ACL*).
- **Symptom:** ST5's own conceptual model §3 already flags this as "currently wrapped by an ST5 ACL MonoBehaviour; relocating the wrap to ST3 is a candidate simplification". ST3's diagram lists the moment-map renderer as ST3-owned and exposes a `Moment0/1Map (RenderTexture)` output going to ST5.
- **Resolution:** ST3 publishes **`IMomentMapRenderer`** (new) — a thin GPU-seam interface returning `MomentMapResult` (plain C#). ST5's `IMomentMapService` calls into `IMomentMapRenderer`. The Unity ACL wrapper now lives in ST3, not ST5. The boundary value type `MomentMapResult` is jointly owned (declared once in a shared types module; see M-21).
- **Rationale:** ST5 flagged the simplification itself; brief §6.5 names "moment maps" as an ST5 work-package output (the *use case*), and §6.3 names rendering as ST3's domain (the *mechanism*). Splitting at the interface puts each side in its natural team. Brief §4.2 constraint 3 (no `UnityEngine` in domain code) — keeping the `RenderTexture → float[]` conversion on ST3's side keeps ST5's Application layer cleaner.
- **Refs:** Brief §6.3, §6.5; `ST3_conceptual_model.puml` `IMom` provided interface; `ST5_conceptual_model.md` §3 candidate-simplification note; `ST5_refactoring_proposal.md` DD-7.
- **Status:** Resolved.

## M-09  Render settings — read view vs. mutator surface

- **Type:** Interface misalignment + overlap (state caching).
- **Teams:** ST3 (owner of live render state), ST4 (needs `IRenderingParameterBounds` to validate edit gestures), ST6 (caches `_minThreshold/_maxThreshold/_activeColorMap`; emits change requests), ST1 (`Config` provides defaults).
- **Symptom:** ST4 drafted `IRenderingParameterBounds` with eight read-only properties. ST6 emits `oRenderChange` (threshold / colormap events). Both teams want to read *and* mutate but with different concerns: ST4 wants to mutate via gesture, ST6 via UI. Currently both reach `VolumeDataSetRenderer` directly. ST6 caches its own copy.
- **Resolution:**
  - ST3 publishes **`IRenderSettings`** (read view: `ThresholdMin/Max`, `ZAxisFactor`, `IsFullResolution`, `ColorMap`, `ProjectionMode`, `ScalingType`, `VignetteIntensity`, plus an `Action SettingsChanged` event). Replaces ST4's `IRenderingParameterBounds`.
  - ST3 publishes **`IRenderSettingsMutator`** (mutator: `SetThreshold`, `SetColorMap`, `SetProjection`, `SetScaling`, `SetZAxisFactor`, `SetVignetteIntensity`, `ResetTransform`, `ResetThreshold`, `ResetZAxis`). Used by ST4 (gesture commits) and ST6 (slider commits).
  - ST6 drops its local cache. Its UI binds against `IRenderSettings` and re-reads on `SettingsChanged`.
  - ST1's `Config` is the *defaults source* read once at startup by ST3's render-settings store; not the live state.
- **Rationale:** Coordination §"interface alignment" case 2: ST6 caching state already owned by ST3 is a representation mismatch that resolves to "drop the cache, subscribe to the event". ST4's `IRenderingParameterBounds` is functionally a subset of `IRenderSettings`; consolidating prevents two parallel surfaces with identical members.
- **Refs:** `ST3_conceptual_model.puml` `ISet` provided interface; `ST4_conceptual_model.puml` `IRenderingParameterBounds`; `ST6_conceptual_model.puml` GUI Render Settings cache.
- **Status:** Resolved.

## M-10  Two meanings of "Selection"

- **Type:** Interface misalignment (terminology + dependency direction).
- **Teams:** ST4 (owns in-flight drag gesture; declared `IFeatureConsumer` with `OnSelectionCreated` event), ST5 (owns the `SelectionBox` feature set and the per-feature focus via `IFeatureSelectionService`).
- **Symptom:** Two unrelated concepts share the word "selection". ST4 declared an event-shaped consumer interface; ST5 declared a direct-call service interface. ST5's DD-15 already addresses the terminology by renaming `FeatureSetType.Selection → SelectionBox`.
- **Resolution:**
  - ST4's `SelectionState` is renamed **`DragGestureState`** in its own diagram (holds start point + in-progress AABB). When the gesture ends, ST4 calls **`IFeatureSetQuery.SetSelectionBoxBounds(min, max)`** directly. The `IFeatureConsumer` event interface is dropped — superseded by direct calls.
  - ST5's `IFeatureSelectionService` covers the per-feature focus (unchanged).
- **Rationale:** Coordination §"interface alignment" case 3 (multiple interfaces for the same need): the event-routing approach (ST4's first draft) and the direct-call approach (ST5's draft) both fit; ST5's draft has lower latency and is already specified in `ST5_interface.md` §3. ST5 DD-15 confirms the terminology side.
- **Refs:** `ST4_conceptual_model.puml` `IFeatureConsumer`; `ST5_interface.md` `IFeatureSetQuery.SetSelectionBoxBounds`; `ST5_refactoring_proposal.md` DD-15.
- **Status:** Resolved.

## M-11  Source-list navigation ("next / previous source")

- **Type:** Interface misalignment (capability with no declared provider).
- **Teams:** ST4 (voice commands `next source list` / `previous source list`; declared `ISourceCatalogue { Count; DisplayNextSet; DisplayPreviousSet }`), ST5 (owns source-list menu but doesn't list this surface).
- **Symptom:** ST4 drafted an interface; ST5 didn't surface a matching one. Currently `FeatureMenuController` is called directly.
- **Resolution:** ST5 adds **`IFeatureListNavigation { void DisplayNextSet(); void DisplayPreviousSet(); }`** to its provided surface, realised by `FeatureMenuController`. The `Count` property ST4 originally wanted is dropped — it's derivable from `IFeatureSetQuery.GetAllFeatureSets().Count`, which ST4 already holds (`coordination.md` case 1: derivable from an existing domain).
- **Rationale:** Minimal new surface; respects DD-9 (ST5 prefers wider grouped interfaces, but for a navigation signal a dedicated 2-method interface keeps ST4's voice-command consumer at minimum coupling).
- **Refs:** `ST4_conceptual_model.puml` `ISourceCatalogue`; brief §6.5 (source-list belongs to ST5).
- **Status:** Resolved.

## M-12  Desktop Mediation Boundary — ST4 → ST6 cross-domain notifications

- **Type:** Interface misalignment.
- **Teams:** ST4 (declared `IDesktopMediationBoundary` with five notification methods), ST6 (no matching surface in its model; currently ST4 reaches into `mainCanvassDesktop` via `Transform.Find`).
- **Symptom:** ST4 wants to notify the desktop that threshold / Z-axis / transform / quick-menu / paint-mode changed. ST6's model lists the same parameters but only as inbound interfaces from ST4 / ST3, not as a dedicated mediation surface.
- **Resolution:** The notifications are *already covered* by:
  - `IRenderSettings.SettingsChanged` (M-09) — threshold, Z-axis, colour map etc.
  - `IInteractionStateProvider.InteractionStateChanged` (new — see M-13) — quick-menu open/closed, paint-mode active, transform-reset.
  
  ST4's `IDesktopMediationBoundary` interface is **dropped**. ST6 subscribes to the two events above. This eliminates one interface entirely and removes ST4 → ST6 direct coupling.
- **Rationale:** Coordination §"interface alignment" case 2: when an importer declares a need already covered by another team's domain, route through the existing capability instead of inventing parallel events.
- **Refs:** `ST4_conceptual_model.puml` `IDesktopMediationBoundary`; `ST6_conceptual_model.puml` inbound interfaces.
- **Status:** Resolved.

## M-13  Interaction state visibility for ST6

- **Type:** Missing component.
- **Teams:** ST6 (needs `IsFullResolution`, `LocomotionState` to grey out controls), ST4 (owns the FSMs but does not declare an outward read view).
- **Symptom:** ST6 lists `iInteract` (interaction / locomotion state) as an inbound need; ST4's model has the FSMs but no read interface.
- **Resolution:** ST4 publishes **`IInteractionStateProvider`** (new): read-only `InteractionState`, `LocomotionState`, `IsPaintModeActive`, `IsQuickMenuOpen` + an `Action InteractionStateChanged` event. ST6 subscribes. ST3's `IsFullResolution` is exposed via `IRenderSettings` (M-09) — it's a render-side, not interaction-side, fact.
- **Rationale:** Coordination §"interface alignment" *missed-during-modelling* case: ST6 declared the need; ST4 has the data; Guild assigns the export to ST4.
- **Refs:** `ST6_conceptual_model.puml` `iInteract`; `ST4_conceptual_model.puml` `LocomotionFSM` / `InteractionFSM`.
- **Status:** Resolved.

## M-14  ST6 reading `RegionCube`/`MaskCube` as Unity `Texture3D`

- **Type:** Interface misalignment (representation mismatch — Unity type crosses boundary).
- **Teams:** ST6 (`DesktopPaintController` requires `RegionCube : Texture3D RFloat` and `MaskCube : Texture3D R16`), ST2 (owner of the underlying voxel and mask buffers).
- **Symptom:** ST6's panel reads Unity `Texture3D` directly. Brief §4.2 constraint 3 forbids domain code from depending on `UnityEngine` types; the same logic discourages putting `Texture3D` in a cross-team contract.
- **Resolution:** Two paths, decided per access pattern:
  - For the *paint preview slice* (a single 2D plane out of the volume) ST2 publishes a `GetVoxelSlice(axis, index) → float[]` and `GetMaskSlice(axis, index) → short[]` via its existing `IRawVoxelAccess` / `IMaskEditState` ports. ST6 builds its own `Texture2D` (this is UI-layer Unity code, so a Unity dependency is fine *inside ST6*).
  - For polygon paint commit, ST6 rasterises the polygon on its side (the point-in-polygon test already in `DesktopPaintController`) and commits the resulting voxel set through `IMaskMutationService.ApplyBrush`. No polygon, and no `UnityEngine.Vector2`, crosses the boundary. This is the path M-04 already described; the previous draft of M-14 that put rasterisation on ST2 conflicted with M-04 and was the source of the Vector2 leak — `IMaskMutationService` therefore exposes no `PaintPolygon` method.
- **Rationale:** Coordination §"interface alignment" case 2 (representation mismatch with adapter direction): plain C# wins per brief §4.2. The adapter sits on the consumer (ST6) since ST6 is a presentation layer; ST2's domain stays Unity-free.
- **Refs:** Brief §4.2 constraint 3; `ST6_conceptual_model.puml` `iMask` interface; `Assets/Scripts/UI/DesktopPaintController.cs` (current implementation).
- **Status:** Resolved.

## M-15  Delegates.cs ownership vs. ST3's locally listed delegates

- **Type:** Overlap (mild).
- **Teams:** ST1 (owns Delegates.cs under ADR-002), ST3 (lists `ColorMapDelegate`, `VDSRDelegate` inside its Runtime Components package).
- **Symptom:** ST3's diagram shows delegate types living inside its boundary. ST1 owns the file.
- **Resolution:** **ST1 owns Delegates.cs** (declarations only). ST3 *fires* events declared there but does not own the type declarations. Any new delegate ST3 wants must be added via the ADR-002 review path. The current 28-line `Tools/Delegates.cs` (source-verified) becomes the seed of the centralised registry. ST3's diagram is updated to show those types as *consumed declarations* rather than owned.
- **Rationale:** ADR-002 already specified; the brief's centralisation argument (event types as cross-cutting contracts) holds.
- **Refs:** `ST1_conceptual_model.md` Delegates note; source `Assets/Scripts/Tools/Delegates.cs`.
- **Status:** Resolved.

## M-16  Per-team persistence capture / restore ports

- **Type:** Interface misalignment (deferred to Day 9).
- **Teams:** ST7 (consumer), every other team (producer).
- **Symptom:** Each team must publish a capture / restore port; the brief schedule fixes the Architecture Guild sign-off on Day 9 (Thu 28 May 2026, today's date 2026-05-26 — sign-off is 2 days out). Today, ST1 proposes one shape (`IPersistenceService.CaptureState() : WorkspaceSnapshot`), ST2 proposes a different shape (`VolumeDataSet snapshot → ST7`), ST3 proposes `ISnap RenderStateSnapshot → ST7`. ST7's own model holds the shape open pending the Day 9 session.
- **Resolution:** A **uniform pattern** is committed in advance so each team can lock its own DTO shape, with the *interface* shape uniform: each team declares an `I<Team>Capture` interface with two methods — `Capture() : <Team>StateDto` and `Restore(<Team>StateDto)`. ST7 holds an ordered list of these and composes them into `WorkspaceSnapshot`. The Day 9 session signs off on the DTOs, not on the interface shape.
  - `IVolumeStateCapture` (ST1) — file path, HDU, current subcube bounds, axis attribute overrides, alt-spectral frame parameters.
  - `IMaskStateCapture` (ST2) — current mask buffer (Int16 array, RLE-encoded) and brush-stroke history if persisted (TBD).
  - `IRenderStateCapture` (ST3) — colour map, scaling type, projection mode, threshold min/max, Z-axis factor, vignette settings.
  - `IInteractionStateCapture` (ST4) — brush configuration, voice push-to-talk toggle, active-dataset index.
  - `IFeatureStateCapture` (ST5) — UserDefined features and their bounds / flags, Imported sets (file path + mapping), SelectionBox if present, display colour / visibility.
  - `IDesktopStateCapture` (ST6) — active tab, panel positions, debug-console contents (truncated).
- **Rationale:** Coordination §"interface alignment": when multiple interfaces exist, the Architecture Guild drafts a shared shape. Lifting the *envelope* to ST7 and pushing the *payload* to each team (per ST5's own argument in §3) lets each team change its DTO without touching ST7. Brief §6.7 ("State contracts with every other sub-team: each declares what its state looks like") explicitly authorises this split.
- **Refs:** Brief §6.7 + §8.2 (Day 9 exit criterion); `ST1_conceptual_model.md` `IPersistenceService` / `WorkspaceSnapshot`; `ST7_conceptual_model.md` §3.1; `ST2_conceptual_model.puml` `Prov_Snap`; `ST3_conceptual_model.puml` `ISnap`.
- **Status:** Resolved (interface shape) / **Open** for DTO field schemas — logged as **IR-01** in the integration risk register; Architecture Guild signs off Day 9 (Thu 28 May 2026). ST1's existing `IPersistenceService` and `WorkspaceSnapshot` (in `ST1_conceptual_model.md`) are retired by this entry and replaced by `IVolumeStateCapture` plus the per-team ports above; diagram refresh is tracked as **IR-06**.

## M-17  ST2's `VolumeDataSet snapshot → ST7` overlaps with ST1's capture path

- **Type:** Overlap (duplicate export path).
- **Teams:** ST1, ST2, ST7.
- **Symptom:** Both ST1 (`IPersistenceService.CaptureState`) and ST2 (`Prov_Snap`) claim a snapshot path to ST7.
- **Resolution:** ST2 has **no direct capture port to ST7**. Its contribution to persistence is wholly via the per-team ports defined in M-16: `IVolumeStateCapture` (ST1) carries the load parameters needed to re-read the FITS file via `IFitsPlugin`; `IMaskStateCapture` (ST2) carries the mutable mask buffer. The "VolumeDataSet snapshot" surface in ST2's puml is removed.
- **Rationale:** Coordination §"resolving interface misalignment" case 1 (derivable; resolve by reattributing to the canonical owner). Eliminates the parallel path with no functional loss.
- **Refs:** `ST2_conceptual_model.puml` `Prov_Snap`; `ST1_conceptual_model.md` `IPersistenceService`.
- **Status:** Resolved.

## M-18  CatalogDataSetRenderer (point-cloud catalogue rendering) — no owner

- **Type:** Missing component.
- **Teams:** None claim it.
- **Symptom:** Source has `Assets/Scripts/CatalogData/` (`CatalogDataSetRenderer`, `CatalogDataSetManager`) for IPAC point-cloud catalogues. ST2 owns the IPAC parser; ST3 owns volume rendering but not catalog point rendering; ST5 owns *feature* catalogues, not point-cloud catalogues.
- **Resolution:** **ST3 owns CatalogDataSetRenderer** by assignment (it is a rendering subsystem). ST2 keeps the IPAC parser / data. ST3 adds `CatalogDataSetRenderer` to its Runtime Components list. The Architecture Guild logs this as a brief-interpretation decision since §6.3 does not mention point-cloud rendering explicitly.
- **Rationale:** Coordination §"resolving interface misalignment" *missed-during-modelling* case: Guild assigns to the most natural owner. §6.3's strategic role ("owner of the volume rendering layer") read in context with §6.4–§6.7 — none of which mention point-cloud rendering — leaves ST3 as the residual owner of all rendering.
- **Refs:** Brief §6.3; source `Assets/Scripts/CatalogData/`.
- **Status:** Resolved with caveat — logged as **IR-02**: ST3 has not yet updated its model to include CatalogDataSetRenderer; expected by next Architecture Guild session.

## M-19  Volume registry — list of loaded datasets

- **Type:** Missing component / overlap.
- **Teams:** ST3 (`VolumeDataSetRenderer[]` array on the scene), ST4 (`DataSetRegistry` on `VolumeInputController`; `VolumeCommandController` also holds a parallel list — duplication flagged in ST4's own diagram).
- **Symptom:** Three places hold lists of "what volumes are loaded right now". ST4's own model flags the duplication.
- **Resolution:** **ST1 owns `IVolumeRegistry`** — a small kernel-level service exposing `IReadOnlyList<IVolumeDataSet> LoadedVolumes`, `IVolumeDataSet ActiveVolume`, `void SetActive(IVolumeDataSet)`, `Action Changed`. Realised inside the kernel composition root. ST3 keeps internal `VolumeDataSetRenderer` instances paired with each `IVolumeDataSet` (1:1). ST4 reads `IVolumeRegistry` instead of its own list (M-03).
- **Rationale:** Coordination §"resolving interface misalignment" *missed-during-modelling* case: a shared piece of state lived in multiple teams. ST1's role as integration custodian (brief §6.1) makes it the natural home.
- **Refs:** `ST4_conceptual_model.puml` `DataSetRegistry` (duplication note).
- **Status:** Resolved.

## M-20  Centralised log stream

- **Type:** Missing component.
- **Teams:** ST6 (needs "Log output stream for Debug tab"), no team supplies.
- **Symptom:** ST6's `iLog` inbound has no producer in any model. Brief §4.2 constraint 3 disallows `UnityEngine.Debug.Log` from the domain layer.
- **Resolution:** **ST1 owns `ILogSink`** — a kernel-level cross-cutting port with `Log(level, source, message)`. Default implementation in ST1's infrastructure forwards to a bounded in-memory ring + the Unity `Debug.Log` adapter for editor visibility. ST6 subscribes to the ring for the Debug tab. Domain code emits via the port (no `UnityEngine` reference).
- **Rationale:** Coordination §"missed-during-modelling"; brief §4.2 constraint 3.
- **Refs:** `ST6_conceptual_model.puml` `iLog`; brief §4.2 constraint 3.
- **Status:** Resolved.

## M-21  Boundary value types — declaration ownership

- **Type:** Interface misalignment (potential redeclaration).
- **Teams:** Various.
- **Symptom:** Multiple value types (`MomentMapResult`, `WorldCoord`, `CartesianCoord`, `FeatureColour`, `DataStats`, `HistogramData`) appear on team boundaries. Two risks: (a) the same type declared twice by different teams; (b) cycles when one team's domain declares a type a second team uses to talk back.
- **Resolution:** A small **shared-types module** under ST1's `PluginInterface/Contracts/` namespace holds boundary value types that genuinely cross more than two teams: `CartesianCoord`, `FeatureColour`, `MomentMapResult`, `DataStats`, `HistogramData`, `VolumeExtents`, `SubcubeBounds`. Each type is a `readonly record struct` or `sealed init`-only class per ST5 DD-12. Two-team-only types stay with the producing team — concretely `WorldCoord` and `SourceStats` are held by ST2 (their producer), not by the ST1 shared module, since each crosses only ST2↔ST5.
- **Rationale:** Coordination §"shared representation conforming to the needs of both" — but kept minimal to honour the project rule on API-surface size.
- **Refs:** Brief §4.2; `ST5_refactoring_proposal.md` DD-12.
- **Status:** Resolved.

## M-22  User information / session information — ST7 placeholder

- **Type:** Not-needed.
- **Teams:** ST7 (lists in *Data Needed*); no team owns.
- **Symptom:** No user-identity subsystem exists in iDaVIE; no team claims it.
- **Resolution:** **Dropped**. ST7's `StateMetadata` records the OS user and wall-clock timestamp at save time; no subsystem is stood up. The line items are removed from ST7's *Data Needed*.
- **Rationale:** Coordination §"resolving interface misalignment" *not-actually-needed* case. Adding a user subsystem solely to populate metadata expands the API surface against the project rule.
- **Refs:** `ST7_responsibilities.md`; `ST7_conceptual_model.md` §2.
- **Status:** Resolved.

## M-23  Shapes/ subsystem (3D drawn cube/sphere/cylinder/cuboid) — no owner

- **Type:** Missing component.
- **Teams:** ST4 (`ChangeShapeSelection()` on `VolumeInputController`), no team's domain model includes shapes.
- **Symptom:** Source has `Assets/Scripts/Shapes/` for user-drawn 3D shape gestures. Not in any conceptual model.
- **Resolution:** **ST4 owns shape gesture state** (which shape is being drawn, current dimensions). Shape geometry is converted to mask voxels at commit time and pushed through `IMaskMutationService` (ST2). The shape geometry itself is not persisted by ST7 — only the resulting mask voxels survive.
- **Rationale:** Shapes are interaction inputs that produce mask edits; they don't have a separate domain identity worth persisting. Coordination §"missed-during-modelling" — Guild assigns to the most natural owner (ST4).
- **Refs:** Source `Assets/Scripts/Shapes/`; `ST4_conceptual_model.puml` `VolumeInputController.ChangeShapeSelection()`.
- **Status:** Resolved.

## M-24  ST4 hardware-input port ownership

- **Type:** Overlap (mild).
- **Teams:** ST4 (declares `IControllerEventStream`, `IVoiceCommandStream`), ST1 (could be a kernel input port).
- **Symptom:** Both ST1 (custodian of integration boundaries) and ST4 (declarer of the need) could plausibly own the port declaration.
- **Resolution:** **ST4 owns the port declarations** (`IControllerEventStream`, `IVoiceCommandStream`). The concrete adapters (SteamVR today, OpenXR-XR-input tomorrow) sit in ST4's ACL. ST1 does not need to mediate — the brief §6.4 names ST4 as the interaction layer owner with an `IInputProvider` abstraction.
- **Rationale:** Coordination §"interface alignment" — declarer owns the shape when the brief assigns the work-package.
- **Refs:** Brief §6.4; `ST4_conceptual_model.puml` Hardware Input Abstraction Layer.
- **Status:** Resolved.

## M-25  ST7 dependency direction — cycle check

- **Type:** Cyclic-risk check.
- **Teams:** All seven.
- **Symptom:** ST7 depends on every other team for capture / restore (M-16). Brief §4.2 constraint 2 forbids cyclic package dependencies.
- **Resolution:** Verified one-direction-only after the M-26 fix. No other team's domain depends on ST7. ST7's remaining outbound edges go to ST1 (`IVolumeStateCapture`, `Config`, `ILogSink`, `IDesktopShell` for mounting persistence panels) and to the per-team capture ports on ST2–ST6; none of those teams has a back-edge into ST7. The save / load *commands* invoked by ST6 and ST4 are exported by ST7; the consumer side of those commands is ST7's UI / voice handlers, which is internal to ST7's interaction with ST4/ST6 (not a back-edge). The ST6 → ST7 → ST6 case originally missed by this entry — ST7 consuming ST6's `IDesktopShell` while ST6 consumed ST7's command interfaces — is resolved by M-26, which relocates `IDesktopShell` to ST1.
- **Rationale:** Coordination §"verify the split does not introduce a circular dependency".
- **Refs:** Brief §4.2 constraint 2; M-26.
- **Status:** Resolved.

## M-26  ST6 ↔ ST7 package cycle via `IDesktopShell`

- **Type:** Cyclic-risk (real cycle missed by M-25).
- **Teams:** ST6, ST7, ST1.
- **Symptom:** ST6 → ST7 (`IWorkspaceSaveCommand`, `IWorkspaceLoadCommand`, `IStateIndexQuery` for save / load triggers) *and* ST7 → ST6 (`IDesktopShell` for mounting the persistence UI panel) — both packages reference interfaces declared in the other. An earlier footnote in `global_model.md` §2 tried to defend this as "not a cycle at the package level because ST6 does not depend on ST7's panel concrete"; that argument misses the point — the cycle exists at the *interface-import* level, which is the package-level dependency brief §4.2 constraint 2 forbids.
- **Resolution:** Relocate `IDesktopShell` from ST6 to ST1 as a cross-cutting UI-mount port — same pattern as `ILogSink` (M-20). ST6's `CanvassDesktop` realises it; ST7's persistence-UI panel (and any future non-ST6 UI contributor) consumes the kernel-declared port. The ST6 → ST7 edge remains; the ST7 → ST6 edge for `IDesktopShell` is dropped (ST7 → ST6 retains only `IDesktopStateCapture`, which is a one-way persistence port consumed by ST7). Cycle dissolved.
- **Rationale:** Brief §4.2 constraint 2. `IDesktopShell` has no ST6-specific domain content — it is purely a mount-point seam — which is exactly the shape ST1's cross-cutting ports already have (`ILogSink`). Lifting it to ST1 keeps the surface uniform and removes the back-edge without changing realiser, consumer behaviour, or the per-team capture-port pattern.
- **Refs:** Brief §4.2 constraint 2; `global_model.md` §2 and §3.1 / §3.6; M-20 (parallel relocation for `ILogSink`).
- **Status:** Resolved.

## M-27  `IVolumeDataSet` exposes `RawVoxelAccess` / `MaskEditState` sub-port handles

- **Type:** Interface misalignment (read-view description vs. consumer expectation).
- **Teams:** ST1 (producer), ST3, ST6 (consumers).
- **Symptom:** `global_model.md` §2 routes ST3 and ST6 to `IRawVoxelAccess` and `IMaskEditState` "via the `IVolumeDataSet` aggregate", but the §3.1 description of `IVolumeDataSet` lists only dims / subcube / header / stats / axis-formatter / status. `ST1_conceptual_model.md`'s class detail shows `VolumeDataSet` holding both ports as public properties (`+ RawVoxelAccess : IRawVoxelAccess`, `+ MaskEditState : IMaskEditState`), so the read-view surface and the held-state surface disagreed.
- **Resolution:** Extend `IVolumeDataSet` with two read-only sub-port getters — `IRawVoxelAccess RawVoxelAccess { get; }` and `IMaskEditState MaskEditState { get; }` — exactly the shape ST1's class detail already exposes. No new contracts are introduced: `IRawVoxelAccess` and `IMaskEditState` already exist (declared by ST1, realised by ST2 per M-04 / M-05). ST5's narrower description in `ST5_interface.md` (dims, subcube, status) and `Feature_BDD.puml` remains a strict subset and stays valid without edits.
- **Rationale:** Sub-ports held inside the aggregate are naturally reached through the aggregate's read view — ST3 needs that route for `VolumeTextureManager` slice fetches; ST6 needs it for the desktop paint-preview slices (M-14). The alternative (consumers receive `IRawVoxelAccess` / `IMaskEditState` separately at construction time) would expand each consumer's constructor surface and lose the natural lifecycle binding to the loaded volume.
- **Refs:** `global_model.md` §2, §3.1; `ST1_conceptual_model.md` "Class Detail"; M-02, M-04, M-05.
- **Status:** Resolved.

---

## Integration risk register (open items)

| ID | Item | Owner | Trigger | Due |
| --- | --- | --- | --- | --- |
| **IR-01** | DTO field schemas for the six per-team capture / restore ports (M-16) | Each owning sub-team + ST7 | Architecture Guild Day 9 sign-off | Thu 28 May 2026 |
| **IR-02** | ST3 to update its conceptual model to include `CatalogDataSetRenderer` (M-18) | ST3 | Next Architecture Guild session | Wed 27 May 2026 |
| **IR-03** | ST2's `Prov_Snap` removed from ST2's diagram (M-17) | ST2 | Diagram refresh after Day 9 | Fri 29 May 2026 |
| **IR-04** | ST4's `IDesktopMediationBoundary` dropped from its diagram; consumers re-wired (M-12) | ST4 | Diagram refresh | Fri 29 May 2026 |
| **IR-05** | `Texture3D`-typed boundaries removed from ST6 model (M-14) | ST6 | Diagram refresh | Fri 29 May 2026 |
| **IR-06** | ST1 conceptual model refreshed: remove `IPersistenceService` / `WorkspaceSnapshot`; add `IVolumeRegistry`, `ILogSink`, `IVolumeStateCapture`, `IVolumeLoader`, `IVolumeDataSet` read view (M-02, M-16, M-19, M-20) | ST1 | Diagram refresh | Fri 29 May 2026 |

## Appendix — ADRs implied

Per coordination.md, every cross-team interface decision produces an ADR. The following are implied by entries above (ADR numbers placeholder; will be filed against ST1's ADR log):

- **ADR-VOL-OWN** — `VolumeDataSet` owned by ST1; rendering and feature systems consume via `IVolumeDataSet` (M-01, M-02).
- **ADR-MASK-OWN** — Mask buffer and edit service owned by ST2; consolidated `IMaskMutationService` interface (M-04).
- **ADR-WCS-FAC** — Three-tier WCS facade registry (`IWcsPlugin` / `IWcsMapping` / `ICoordinateTransformer`) (M-06).
- **ADR-MOMENT-SEAM** — Moment-map seam relocated to ST3 (`IMomentMapRenderer`) (M-08).
- **ADR-RENDER-SETTINGS** — `IRenderSettings` / `IRenderSettingsMutator` consolidate ST4/ST6 render-side surfaces (M-09).
- **ADR-SELECTION-NAMING** — `SelectionBox` vs. per-feature focus terminology + direct-call instead of event for box commit (M-10).
- **ADR-PERSIST-PATTERN** — One uniform `I<Team>Capture` shape; per-team DTO schemas (M-16).
- **ADR-VOL-REG** — `IVolumeRegistry` owned by ST1; ST4's parallel list removed (M-19).
- **ADR-LOG-SINK** — `ILogSink` kernel port owned by ST1 (M-20).
- **ADR-SHARED-TYPES** — Boundary value types module under ST1 contracts (M-21).
