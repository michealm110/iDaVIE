/*
 * WE2 - AFTER
 * Application service over the WCS_TRANSFORM plug-in capability.
 */

using System;

namespace DataIO.Wcs
{
    public sealed class WcsCoordinateService
    {
        private readonly IWcsTransformCapability _wcs;

        public WcsCoordinateService(IWcsTransformCapability wcs)
        {
            _wcs = wcs ?? throw new ArgumentNullException(nameof(wcs));
        }

        public WcsPoint3D[] PixelToWorld(IntPtr frame, ReadOnlySpan<WcsPoint3D> pixels)
        {
            EnsureFrame(frame);
            var request = WcsTransformRequest.PixelToWorld(pixels.ToArray());
            return _wcs.TransformPoints(frame, request);
        }

        public WcsPoint3D GetFitsCoordinates(IntPtr frame, WcsPoint3D dataCoordinate)
        {
            return PixelToWorld(frame, stackalloc[] { dataCoordinate })[0];
        }

        public WcsMeasurement MeasureSelection(IntPtr frame, WcsPoint3D startPoint, WcsPoint3D endPoint)
        {
            WcsPoint3D[] worldPoints = PixelToWorld(frame, stackalloc[] { startPoint, endPoint });
            return _wcs.ComputeDistance(frame, worldPoints[0], worldPoints[1]);
        }

        public WcsPoint3D[] WorldToPixel(IntPtr frame, ReadOnlySpan<WcsPoint3D> worldPoints)
        {
            EnsureFrame(frame);
            var request = WcsTransformRequest.WorldToPixel(worldPoints.ToArray());
            return _wcs.TransformPoints(frame, request);
        }

        private static void EnsureFrame(IntPtr frame)
        {
            if (frame == IntPtr.Zero)
                throw new ArgumentException("A WCS frame handle is required.", nameof(frame));
        }
    }
}
