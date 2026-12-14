namespace ProjectB.Contracts;

/// <summary>
/// Converts CS2 world coordinates into the normalized 2D map plane used by Project B.
/// Bounds must come from the administrator's real map calibration; values are never guessed.
/// </summary>
public sealed class MapCalibration
{
    public double MinWorldX { get; init; }
    public double MaxWorldX { get; init; }
    public double MinWorldY { get; init; }
    public double MaxWorldY { get; init; }
    public double YawOffsetDegrees { get; init; }

    public bool IsValid =>
        double.IsFinite(MinWorldX) &&
        double.IsFinite(MaxWorldX) &&
        double.IsFinite(MinWorldY) &&
        double.IsFinite(MaxWorldY) &&
        double.IsFinite(YawOffsetDegrees) &&
        MinWorldX < MaxWorldX &&
        MinWorldY < MaxWorldY &&
        YawOffsetDegrees is >= -360 and <= 360;

    public bool TryTransform(
        double worldX,
        double worldY,
        double sourceYawDegrees,
        out double x,
        out double y,
        out double yaw)
    {
        x = 0;
        y = 0;
        yaw = 0;

        if (!IsValid ||
            !double.IsFinite(worldX) ||
            !double.IsFinite(worldY) ||
            !double.IsFinite(sourceYawDegrees) ||
            worldX < MinWorldX || worldX > MaxWorldX ||
            worldY < MinWorldY || worldY > MaxWorldY)
        {
            return false;
        }

        x = (worldX - MinWorldX) / (MaxWorldX - MinWorldX);
        // CS2 world Y increases to the left; the desktop canvas Y increases downward.
        y = 1.0 - ((worldY - MinWorldY) / (MaxWorldY - MinWorldY));
        // Convert Source yaw into the canvas convention, then apply per-map calibration.
        yaw = NormalizeDegrees(-sourceYawDegrees + YawOffsetDegrees);
        return true;
    }

    private static double NormalizeDegrees(double value)
    {
        var normalized = value % 360.0;
        return normalized < 0 ? normalized + 360.0 : normalized;
    }
}
