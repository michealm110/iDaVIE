/*
 * WE2 - AFTER
 * Test double for the public WCS boundary.
 */

using System;
using System.Linq;

namespace DataIO.Wcs
{
    public sealed class FakeWcsTransformCapability : IWcsTransformCapability
    {
        public WcsTransformRequest? LastRequest { get; private set; }

        public WcsPoint3D[] TransformPoints(IntPtr frame, WcsTransformRequest request)
        {
            LastRequest = request;
            return request.InputPoints.ToArray();
        }

        public WcsMeasurement ComputeDistance(IntPtr frame, WcsPoint3D start, WcsPoint3D end)
        {
            return new WcsMeasurement(
                Math.Abs(end.X - start.X),
                Math.Abs(end.Y - start.Y),
                Math.Abs(end.Z - start.Z),
                0.0);
        }
    }
}
