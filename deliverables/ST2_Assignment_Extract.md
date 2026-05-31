# ST2 Assignment Extract and Working Brief

This document extracts the parts of `iDaVIE_Refactoring_Assignment_FINAL_1.pdf` that are directly relevant to Sub-team 2. It excludes per-student deliverables. It is intended to be usable by human contributors and AI tools as the working brief for Sub-team 2 planning, review, and document generation.

## 1. How to Use This Document

Use this file as the assignment-derived source of truth for Sub-team 2 scope. When producing or reviewing ST2 material, check that the work traces back to one or more sections here.

AI-assisted work should use this document to:

- identify whether a requested change is inside Sub-team 2 scope
- keep requirements, design, test strategy, and worked examples aligned with the assignment
- check that deliverables address the relevant learning outcomes and SWEBOK knowledge areas
- avoid drifting into per-student deliverables or other sub-team ownership

## 2. Sub-team 2 Scope

Sub-team 2 is the **Data I/O and FITS/WCS Plug-ins** work package.

The behavioural element owned by Sub-team 2 is the C/C++ data plumbing, specifically:

- FITS reading and writing
- VOTable handling
- WCS coordinate transformations
- downsampling
- statistics

The assignment says this data plumbing must be recast as **kernel plug-ins**.

## 3. Strategic Drivers

The assignment frames the refactoring effort around two strategic drivers:

1. **Maintainability:** ISO/IEC 25010:2023 maintainability, specifically modularity, analysability, modifiability and testability, with reusability as a supporting concern.
2. **Platform migration:** migration from Unity 5-era patterns to Unity 6, including the new Input system, scriptable render pipelines, package-based architecture and modern C#. The refactored architecture must make this migration routine.

For ST2, these drivers mean the data layer must be isolated from Unity-facing code. FITS parsing, WCS handling, statistics, downsampling and source-finding should be testable and replaceable without loading Unity scenes or depending on `UnityEngine` or SteamVR types.

## 4. Target Architecture Context

The assignment fixes the target architectural style. Teams compete on how well they realise it, not on choosing a different style.

The target architecture is:

- **Client-server at system level:** the Unity 6 VR client handles rendering, input and presentation; the server hosts data, domain logic, plug-in execution and long-running computation.
- **Micro-kernel server:** a small stable kernel exposes a versioned plug-in contract. Data formats, domain operations and coordinate systems are realised as C/C++ plug-ins.
- **Layered kernel:** Domain -> Application -> Infrastructure -> Plug-in Host, with strict downward dependencies only.
- **Unity anti-corruption layer:** Unity 6 APIs are isolated so domain logic is testable outside Unity and the Unity 5 to Unity 6 migration is contained.

For ST2, this means FITS, WCS and data-operation logic should sit on the server/domain side of the architecture, not in Unity scene scripts or rendering components.

## 5. Mandatory Constraints Relevant to ST2

The assignment imposes architectural constraints that directly affect ST2:

- Domain code must not transitively depend on UnityEngine or SteamVR types.
- Every public API boundary between layers or components must be expressed as an interface and covered by at least one test double.
- The C/C++ plug-in contract must be versioned and ABI-stable within a major version.
- Circular dependencies between top-level components are a fail condition.
- SOLID and GRASP violations must be refactored or justified as documented trade-offs.

For ST2, the public boundaries are the FITS I/O, WCS transform, statistics, downsampling and source-finding capability surfaces. These boundaries should appear as ABI vtables or host-facing service interfaces, and the test strategy must include fakes, mocks or replacement plug-ins for them.

## 6. Learning Outcomes Relevant to ST2

The assignment learning outcomes provide context for the ST2 work package:

- **LO1 - Analysability:** benchmark maintainability of the C#/C++ codebase using static analysis and CK metrics.
- **LO2 - Requirements engineering:** elicit, document and prioritise maintainability NFRs and translate them into testable architectural drivers.
- **LO3 - Software architecture:** design a client-server, micro-kernel backend with layered internals and C/C++ plug-ins.
- **LO4 - Software design:** apply SOLID and GRASP to create loosely coupled, cohesive components.
- **LO5 - Software construction:** specify Unity 5 to Unity 6 refactoring using diagrams, dependency graphs and worked design-level examples.
- **LO6 - Software testing:** design coverage targets, dependency isolation, mocking strategies and CI quality gates.
- **LO7 - Project management:** operate as a sub-team using Scrum-of-Scrums, Kanban, CI/CD and cross-sub-team integration.
- **LO9 - Communication:** defend the architecture and refactoring proposal with trade-off analysis.

**LO8 - Professional practice** applies to AI/tool-use reporting at team and student level, but this extract excludes per-student deliverables.

## 7. SWEBOK Knowledge Areas Relevant to ST2

The assignment maps the work to SWEBOK knowledge areas. For Sub-team 2, the relevant areas are:

- **Software Requirements:** document functional and non-functional requirements traceable to ISO/IEC 25010 maintainability. For ST2, this covers FITS I/O, WCS, statistics, downsampling, source-finding, and future data-format support.
- **Software Architecture:** apply the client-server, micro-kernel, layered, plug-in target style. For ST2, this means data-format, coordinate-system, and data-operation plug-ins behind the kernel ABI.
- **Software Design:** provide class/component diagrams, SOLID and GRASP audit, and design trade-off analysis. For ST2, this covers the `FitsReader`, `AstTool`, and `DataAnalysis` responsibility split.
- **Software Construction:** provide worked refactoring examples with before/after UML, dependency graphs, and CK metric deltas. For ST2, this is design-level construction evidence rather than production code changes.
- **Software Testing:** define a sub-team testability strategy, coverage targets, dependency isolation, and CI quality gates. For ST2, this means Unity-free plug-in conformance, property-based FITS/WCS tests, and test doubles for public boundaries.
- **Software Maintenance:** provide corrective and preventive refactoring evidence against the ISO/IEC 25010 maintainability baseline.
- **Software Configuration Management:** keep the GitHub fork, CI definitions, ABI artefacts, and metric evidence versioned.
- **Software Engineering Management:** operate through Scrum-of-Scrums, Kanban tracking, sprint cadence, and integration risk management.
- **Software Engineering Process:** use daily stand-ups, sprint planning/review/retrospective, and CI/CD from Day 2.
- **Software Quality:** use ISO/IEC 25010 maintainability sub-characteristics, CK metrics, quality gates, and before/after evidence.

Software Engineering Professional Practice applies to AI/tool-use reporting and individual reflection, but this extract does not include per-student deliverables.

## 8. Maintainability Metrics Relevant to ST2

Each sub-team must produce two metric snapshots for its allocated code:

- a Day 2 baseline
- a Day 13 projected snapshot showing what the proposed refactoring would deliver

The projected snapshot must be supported by worked refactoring examples. Speculative metric improvements without evidence are not accepted.

Mandatory CK thresholds:

| Metric | Assignment threshold |
|---|---|
| WMC | <= 20 domain; <= 40 adapters |
| DIT | <= 4 |
| NOC | <= 5 |
| CBO | <= 14 domain; <= 25 orchestrators; cycles forbidden |
| RFC | <= 50 |
| LCOM | <= 0.5 |

Additional metric families relevant to ST2:

- **Modularity:** CBO, fan-in/fan-out, dependency cycles, instability, DSM/package dependencies, architecture violations.
- **Analysability:** cyclomatic complexity, cognitive complexity, LOC, method/class size, nesting depth, duplication, code smells, public API documentation density.
- **Modifiability:** change impact, propagation cost, technical debt, maintainability index, churn, hotspots.
- **Testability:** branch/line coverage, condition/decision coverage, dependency isolation, mocking difficulty, interface size, fan-out and test-affecting smells.

The assignment-level coverage targets are >= 70% for domain code, >= 50% overall, with Unity-bound code tracked but not part of the strict target.

For ST2, the metric story should focus on the current `FitsReader`, `AstTool` and `DataAnalysis` coupling/complexity, and on the projected improvement from plug-in boundaries, adapters, smaller modules and Unity-free tests.

## 9. ST2 Requirements Engineering Obligations

Sub-team 2 must:

- document current `FitsReader`, `AstTool`, and `DataAnalysis` behaviour from published descriptions
- catalogue upcoming requirements:
  - subcube loading
  - HDU selection beyond HDU 0
  - MUSE/NIRSpec/MIRI compatibility
  - streaming

This section primarily supports **LO2** and **Software Requirements**, with **LO1** and **Software Maintenance** providing the evidence base for maintainability problems in the current code.

## 10. ST2 Software Architecture Obligations

Sub-team 2 must:

- recast `FitsReader`, `AstTool`, and `DataAnalysis` as three independently loadable plug-ins behind the kernel ABI
- define the boundary between data-format plug-ins and data-operation plug-ins
- keep FITS, VOTable and TIFF as data-format plug-ins
- keep statistics, downsampling and source-finding as data-operation plug-ins
- express public boundaries as ABI vtables or service interfaces

This section primarily supports **LO3** and **Software Architecture**.

## 11. ST2 Software Design Obligations

Sub-team 2 must:

- split `FitsReader` by single responsibility:
  - parsing
  - indexing
  - caching
  - axis selection
- use the Strategy pattern for downsampling
- use the Adapter pattern for legacy CFITSIO/AstLib bindings
- apply GRASP Information Expert so statistical calculations are co-located with the relevant data structures

This section primarily supports **LO4** and **Software Design**.

## 12. ST2 Software Construction Obligations

Sub-team 2 must provide worked refactoring examples, including:

- before/after of one `FitsReader` method, including ownership of unmanaged memory
- WCS coordinate transformations as a pure function plug-in with no Unity dependency

The assignment is design-only: no upstream production code is changed. Construction competency is shown through worked examples, UML, dependency graphs, CK metric deltas, and prototype code where useful.

This section primarily supports **LO5** and **Software Construction**.

## 13. ST2 Software Testing Obligations

Sub-team 2 must provide:

- a reference FITS corpus, synthetic plus public, for plug-in conformance testing
- property-based tests for round-trip FITS read/write and WCS transformations
- an isolation strategy so plug-in tests run without Unity
- test doubles for public boundaries, including fake host services, mock WCS contexts, synthetic data buffers and replacement plug-ins where appropriate

This section primarily supports **LO6** and **Software Testing**.

## 14. ST2 Management, CI and Integration Obligations

Sub-team 2 must maintain:

- a sub-team Kanban with explicit dependencies on Sub-team 1 for the ABI
- a sub-team Kanban with explicit dependencies on Sub-team 3 for texture format
- a daily sync with Sub-team 3 for texture interop

Process and CI rules that affect ST2:

- no single sub-team owns team-level quality, CI/CD, metrics or benchmarking; these are coordinated through the Quality Guild
- each sub-team has a Quality Champion responsible for metrics, CI status, baseline benchmark and worked-refactoring evidence for that sub-team
- all worked refactoring example code lives under `/refactoring-examples`, one folder per sub-team
- by Day 10, PRs introducing architecture violations, circular dependencies or CK threshold breaches should be blocked from merge
- CI should run static analysis, metric checks and the relevant test harnesses

This section primarily supports **LO7**, **Software Engineering Management**, **Software Engineering Process**, and **Software Configuration Management**.

## 15. Modelling and Artefact Rules Relevant to ST2

The assignment requires diagrams and examples to be source-controlled in text-based formats where possible.

Use:

- UML for class, component, sequence and state-machine diagrams
- SysML for requirements diagrams, block definition diagrams and parametric diagrams where appropriate
- PlantUML, Mermaid or `.drawio` XML rather than binary-only diagrams

For ST2, this applies to plug-in component diagrams, FITS/WCS sequence diagrams, worked refactoring examples, dependency graphs, and any architecture/testability diagrams.

## 16. AI / GenAI Usage Rules Relevant to ST2

AI tools are permitted and expected, but outputs must be reviewed and defensible.

Relevant rules:

- AI-generated artefacts must be understood and defensible by the submitting student or sub-team
- every sub-team maintains an AI tool usage log, consolidated at team level
- verbatim AI output must not be passed off as human-authored prose in the final report
- during pitch/interviews, the panel may ask any team member to explain any design decision or code
- AI may be used for requirements drafting, ADR drafting, code skeletons, test generation, refactoring proposals, diagram generation, metric interpretation and prose editing
- AI may not be used for peer-rating, contribution logs, individual reflections, or live pitch/interview defence

For ST2, AI-generated ABI explanations, design text, diagrams, test plans and prototype code must be reviewed against the assignment extract, the Team 1 ABI contract, and the actual repository state.

## 17. ST2 Deliverables

The ST2-specific deliverables from the work-package section are:

- plug-in design document for each of the three data plug-ins
- C ABI binding header samples
- conformance test plan

The common sub-team deliverables from assignment section 9.2 are:

- sub-team requirements document, 1-2 pages
- sub-team design document, 5-10 pages for a four-person sub-team
- two worked refactoring examples
- sub-team test strategy, 2-4 pages
- sub-team Kanban/Trello snapshot at the end of each sprint
- daily stand-up notes in a single shared file

This section supports **LO9** and **Software Quality**, because these artefacts are the evidence base for defending the ST2 architecture and trade-offs.

## 18. Pitch and Defence Context

The final team pitch expects a maintainability and migration story supported by evidence.

The suggested pitch structure includes:

- iDaVIE pain points with metrics
- target architecture
- worked refactoring examples with before/after CK numbers
- testability and Unity 6 migration plan
- trade-offs and risk

For ST2, the defensible story is that FITS I/O, WCS transforms and data operations move from Unity-facing native wrappers into explicit micro-kernel plug-ins with ABI contracts, adapters around CFITSIO/AST, Unity-free conformance tests and measurable maintainability improvements.

## 19. AI Tool Guidance

When using AI tools to generate, review or edit ST2 work, apply these rules:

- Keep ST2 focused on data plumbing: FITS, VOTable, WCS, statistics, downsampling and source-finding.
- Treat Sub-team 1's ABI contract as authoritative for vtable signatures, status codes, struct layouts, ownership and threading rules.
- Treat Sub-team 3 as owner of rendering and texture upload; ST2 owns typed buffers, metadata and data-operation outputs.
- Do not add Unity or SteamVR dependencies to ST2 domain logic.
- Do not invent new ABI fields when the issue can be handled by a capability-specific contract or handoff document.
- Tie requirements back to ISO/IEC 25010 maintainability and the relevant LO/SWEBOK area.
- For tests, prefer Unity-free native harnesses, synthetic fixtures, property-based checks and explicit test doubles.
- For design, make SOLID and GRASP implications explicit rather than using them as labels.

## 20. Traceability Checklist

Use this checklist when reviewing ST2 documents:

| Assignment expectation | Evidence should appear in |
|---|---|
| Current `FitsReader`, `AstTool`, `DataAnalysis` behaviour | Requirements document; design document |
| Upcoming requirements: subcube, HDU selection, MUSE/NIRSpec/MIRI, streaming | Requirements document; roadmap |
| Three independently loadable plug-ins behind kernel ABI | Design document; plug-in appendices; ABI sample |
| Boundary between data-format and data-operation plug-ins | Design document; test strategy |
| Single Responsibility split of `FitsReader` | FitsReader design appendix; worked example |
| Strategy pattern for downsampling | DataAnalysis design appendix |
| Adapter for CFITSIO/AstLib bindings | FitsReader and WCS appendices; prototype |
| GRASP Information Expert for statistics | DataAnalysis design appendix |
| FITS worked refactoring example | Worked examples directory |
| WCS pure-function plug-in example | Worked examples directory; WCS appendix |
| Reference FITS corpus | Test strategy; conformance test plan |
| Property-based FITS/WCS tests | Test strategy; conformance test plan |
| Unity-free plug-in test isolation | Test strategy; native harness |
| Sub-team 1 ABI dependency | Deliverables map; design; management notes |
| Sub-team 3 texture dependency | Texture handoff document; management notes |
| Public boundary interfaces and test doubles | Design document; test strategy |
| Metric snapshots and CK deltas | Worked examples; Quality Guild dashboard |
| Text-based UML/SysML diagrams | Design document; worked examples |
| AI-assisted artefacts reviewed and defensible | AI usage log; review notes |

## 21. Out of Scope for This Extract

This extract intentionally excludes:

- per-student reflections
- peer-rated contribution tables
- team-level AI usage log details
- implementation ownership outside ST2
- rendering implementation owned by Sub-team 3
- interaction, desktop GUI, feature-domain and persistence implementation owned by other sub-teams
