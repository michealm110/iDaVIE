# Legacy SaveSubMask to ABI Mapping

`SaveSubMask` is no longer treated as the architectural boundary. In the target
design it becomes a kernel-side C# service method over the FITS plug-in capability.

| Legacy concern | ABI target |
|---|---|
| `FitsReader.SaveSubMask(...)` | `FitsMaskWriter.SaveSubMask(...)` calling `IFitsIoCapability` |
| `fitsPtr` from `idavie_native` | Opaque `idv_fits_file_handle_t` returned by the plug-in |
| `firstPix` / `lastPix` managed arrays | `idv_region_request_t` start/end coordinates |
| C# `IntPtr maskData` | Borrowed `const int16_t*` mask data plus explicit voxel count |
| CFITSIO status codes | `idv_status_t` at the ABI boundary; CFITSIO codes remain adapter-private |
| `FitsNativeBridge` P/Invoke declarations | Replaced by `PrototypeFitsPluginApi`, which resolves the prototype FITS_IO vtable |
| `native_plugins_cmake/fits_reader.cpp` | Replaced by a loadable FITS plug-in using a CFITSIO adapter |

Ownership rule: the caller owns the mask input buffer for the duration of the call.
The plug-in owns only buffers it allocates and returns through ABI buffer handles.
