# Refactoring Examples

This directory contains assignment construction evidence and small prototypes.

## Layout

```text
refactoring-examples/
└── subteam2/
    ├── abi-prototype/      # runnable C/C++ plug-in ABI harness
    └── worked-examples/    # before/after worked refactoring examples
```

Keep these two concerns separate:

- `abi-prototype/` is executable prototype code: ABI header, native plug-ins,
  CFITSIO adapter, and the conformance harness.
- `worked-examples/` is assignment evidence: before/after code excerpts,
  diagrams, CK deltas, and SOLID/GRASP notes.

Generated build output belongs under `abi-prototype/build/` and is ignored.

