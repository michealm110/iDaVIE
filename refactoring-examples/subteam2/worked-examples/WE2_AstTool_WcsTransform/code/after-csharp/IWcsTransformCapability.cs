/*
 * WE2 - AFTER
 * Public boundary for WCS coordinate transforms.
 */

using System;

namespace DataIO.Wcs
{
    public interface IWcsTransformCapability
    {
        WcsPoint3D[] TransformPoints(IntPtr frame, WcsTransformRequest request);

        WcsMeasurement ComputeDistance(IntPtr frame, WcsPoint3D start, WcsPoint3D end);
    }
}
