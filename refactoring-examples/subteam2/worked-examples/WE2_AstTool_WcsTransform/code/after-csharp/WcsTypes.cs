/*
 * WE2 - AFTER
 * Unity-free WCS request/value types for the kernel-side application layer.
 */

using System;

namespace DataIO.Wcs
{
    public enum WcsCoordinateSpace
    {
        Pixel = 1,
        World = 2,
        Spectral = 3,
        AlternateSpectral = 4
    }

    public readonly struct WcsPoint3D
    {
        public WcsPoint3D(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double X { get; }
        public double Y { get; }
        public double Z { get; }
    }

    public readonly struct WcsMeasurement
    {
        public WcsMeasurement(double xLength, double yLength, double zLength, double angle)
        {
            XLength = xLength;
            YLength = yLength;
            ZLength = zLength;
            Angle = angle;
        }

        public double XLength { get; }
        public double YLength { get; }
        public double ZLength { get; }
        public double Angle { get; }
    }

    public readonly struct WcsTransformRequest
    {
        public WcsTransformRequest(
            WcsCoordinateSpace fromSpace,
            WcsCoordinateSpace toSpace,
            ReadOnlyMemory<WcsPoint3D> inputPoints)
        {
            if (inputPoints.Length == 0)
                throw new ArgumentException("At least one point is required.", nameof(inputPoints));

            FromSpace = fromSpace;
            ToSpace = toSpace;
            InputPoints = inputPoints;
        }

        public WcsCoordinateSpace FromSpace { get; }
        public WcsCoordinateSpace ToSpace { get; }
        public ReadOnlyMemory<WcsPoint3D> InputPoints { get; }

        public static WcsTransformRequest PixelToWorld(ReadOnlyMemory<WcsPoint3D> points)
            => new WcsTransformRequest(WcsCoordinateSpace.Pixel, WcsCoordinateSpace.World, points);

        public static WcsTransformRequest WorldToPixel(ReadOnlyMemory<WcsPoint3D> points)
            => new WcsTransformRequest(WcsCoordinateSpace.World, WcsCoordinateSpace.Pixel, points);
    }
}
