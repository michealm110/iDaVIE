/*
 * WE2 - AFTER
 * Excerpt: adapter shape for a WCS_TRANSFORM capability.
 *
 * Production code may generate this binding from the ABI header. This worked
 * example keeps only the transform_points surface needed by Transform3D.
 */

using System;

namespace DataIO.Wcs
{
    public sealed class PrototypeWcsPluginApi : IWcsTransformCapability
    {
        private readonly IWcsTransformCapability _nativeCapability;

        public PrototypeWcsPluginApi(IWcsTransformCapability nativeCapability)
        {
            _nativeCapability = nativeCapability ?? throw new ArgumentNullException(nameof(nativeCapability));
        }

        public WcsPoint3D[] TransformPoints(IntPtr frame, WcsTransformRequest request)
        {
            // Real adapter responsibilities:
            // - marshal WcsTransformRequest to idv_coordinate_transform_request_t
            // - call idv_wcs_transform_v1_t.transform_points
            // - query returned buffer with get_buffer_info
            // - copy result into WcsPoint3D[]
            // - release the plugin-owned buffer
            return _nativeCapability.TransformPoints(frame, request);
        }

        public WcsMeasurement ComputeDistance(IntPtr frame, WcsPoint3D start, WcsPoint3D end)
        {
            // Real adapter responsibility: call idv_wcs_transform_v1_t.compute_distance
            // and map idv_distance_result_t into WcsMeasurement.
            return _nativeCapability.ComputeDistance(frame, start, end);
        }
    }
}
