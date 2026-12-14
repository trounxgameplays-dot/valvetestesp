namespace ProjectB.Contracts;

/// <summary>
/// Converts real CS2 dedicated-server world coordinates into normalized map-image coordinates.
/// A calibration is either a measured affine transform (preferred) or the legacy axis-aligned bounds.
/// </summary>
public sealed class MapCalibration
{
    // Legacy axis-aligned calibration, retained for existing server config files.
    public double MinWorldX { get; init; }
    public double MaxWorldX { get; init; }
    public double MinWorldY { get; init; }
    public double MaxWorldY { get; init; }

    // Optional affine transform:
    // mapX = AffineA * worldX + AffineB * worldY + AffineC
    // mapY = AffineD * worldX + AffineE * worldY + AffineF
    public double? AffineA { get; init; }
    public double? AffineB { get; init; }
    public double? AffineC { get; init; }
    public double? AffineD { get; init; }
    public double? AffineE { get; init; }
    public double? AffineF { get; init; }

    public double YawOffsetDegrees { get; init; }
    public int ReferencePointCount { get; init; }
    public double ReferenceRmsError { get; init; }
    public double ReferenceMaxError { get; init; }
    public string? FitVersion { get; init; }
    public MapCalibrationReferencePoint[]? ReferencePoints { get; init; }

    public bool UsesAffineTransform =>
        AffineA.HasValue && AffineB.HasValue && AffineC.HasValue &&
        AffineD.HasValue && AffineE.HasValue && AffineF.HasValue;

    public bool IsValid
    {
        get
        {
            var hasAnyAffineCoefficient =
                AffineA.HasValue || AffineB.HasValue || AffineC.HasValue ||
                AffineD.HasValue || AffineE.HasValue || AffineF.HasValue;

            if (hasAnyAffineCoefficient)
            {
                if (!UsesAffineTransform)
                    return false;

                var values = new[]
                {
                    AffineA!.Value, AffineB!.Value, AffineC!.Value,
                    AffineD!.Value, AffineE!.Value, AffineF!.Value,
                    YawOffsetDegrees, ReferenceRmsError, ReferenceMaxError
                };

                if (values.Any(value => !double.IsFinite(value)) ||
                    YawOffsetDegrees is < -360 or > 360 ||
                    ReferencePointCount < 4 ||
                    ReferenceRmsError < 0 ||
                    ReferenceMaxError < 0 ||
                    ReferencePoints is null ||
                    ReferencePoints.Length != ReferencePointCount ||
                    ReferencePoints.Any(point =>
                        point is null ||
                        string.IsNullOrWhiteSpace(point.Label) ||
                        point.Label.Length > 32 ||
                        !double.IsFinite(point.WorldX) || !double.IsFinite(point.WorldY) ||
                        !double.IsFinite(point.MapX) || !double.IsFinite(point.MapY) ||
                        point.MapX is < 0 or > 1 || point.MapY is < 0 or > 1))
                {
                    return false;
                }

                var determinant = (AffineA.Value * AffineE.Value) - (AffineB.Value * AffineD.Value);
                return Math.Abs(determinant) > 1e-15;
            }

            return
                double.IsFinite(MinWorldX) &&
                double.IsFinite(MaxWorldX) &&
                double.IsFinite(MinWorldY) &&
                double.IsFinite(MaxWorldY) &&
                double.IsFinite(YawOffsetDegrees) &&
                MinWorldX < MaxWorldX &&
                MinWorldY < MaxWorldY &&
                YawOffsetDegrees is >= -360 and <= 360;
        }
    }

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
            !double.IsFinite(sourceYawDegrees))
        {
            return false;
        }

        double directionX;
        double directionY;

        if (UsesAffineTransform)
        {
            var a = AffineA!.Value;
            var b = AffineB!.Value;
            var c = AffineC!.Value;
            var d = AffineD!.Value;
            var e = AffineE!.Value;
            var f = AffineF!.Value;

            x = (a * worldX) + (b * worldY) + c;
            y = (d * worldX) + (e * worldY) + f;

            var sourceRadians = sourceYawDegrees * Math.PI / 180.0;
            var worldDirectionX = Math.Cos(sourceRadians);
            var worldDirectionY = Math.Sin(sourceRadians);
            directionX = (a * worldDirectionX) + (b * worldDirectionY);
            directionY = (d * worldDirectionX) + (e * worldDirectionY);
        }
        else
        {
            if (worldX < MinWorldX || worldX > MaxWorldX ||
                worldY < MinWorldY || worldY > MaxWorldY)
            {
                return false;
            }

            x = (worldX - MinWorldX) / (MaxWorldX - MinWorldX);
            // CS2 world Y increases to the left; the desktop canvas Y increases downward.
            y = 1.0 - ((worldY - MinWorldY) / (MaxWorldY - MinWorldY));

            var sourceRadians = sourceYawDegrees * Math.PI / 180.0;
            directionX = Math.Cos(sourceRadians);
            directionY = -Math.Sin(sourceRadians);
        }

        // The map's image origin is the upper-left corner. Out-of-map positions are rejected,
        // never clamped or made up.
        if (!double.IsFinite(x) || !double.IsFinite(y) ||
            x is < 0 or > 1 || y is < 0 or > 1)
        {
            x = 0;
            y = 0;
            return false;
        }

        if (!double.IsFinite(directionX) || !double.IsFinite(directionY) ||
            Math.Abs(directionX) + Math.Abs(directionY) < 1e-15)
        {
            x = 0;
            y = 0;
            return false;
        }

        yaw = NormalizeDegrees(Math.Atan2(directionY, directionX) * 180.0 / Math.PI + YawOffsetDegrees);
        return true;
    }

    private static double NormalizeDegrees(double value)
    {
        var normalized = value % 360.0;
        return normalized < 0 ? normalized + 360.0 : normalized;
    }
}

/// <summary>A measured correspondence between an in-world landmark and its normalized map-image point.</summary>
public sealed record MapCalibrationReferencePoint(
    double WorldX,
    double WorldY,
    double MapX,
    double MapY,
    string Label);

/// <summary>
/// Fits a 2D affine transform from measured points. At least four non-collinear references are
/// required so the residual error is measurable instead of reporting a perfect three-point fit.
/// </summary>
public static class MapCalibrationFitter
{
    public const string CurrentFitVersion = "affine-lsq-v1";

    public static bool TryFit(
        IReadOnlyCollection<MapCalibrationReferencePoint> points,
        out MapCalibration? calibration,
        out string? error)
    {
        calibration = null;
        error = null;

        if (points is null || points.Count < 4)
        {
            error = "At least four measured reference points are required.";
            return false;
        }

        if (points.Any(point =>
                point is null ||
                !double.IsFinite(point.WorldX) ||
                !double.IsFinite(point.WorldY) ||
                !double.IsFinite(point.MapX) ||
                !double.IsFinite(point.MapY) ||
                point.MapX is < 0 or > 1 ||
                point.MapY is < 0 or > 1))
        {
            error = "Every point must contain finite world coordinates and normalized map coordinates between 0 and 1.";
            return false;
        }

        var array = points.ToArray();
        var centerX = array.Average(point => point.WorldX);
        var centerY = array.Average(point => point.WorldY);
        var scaleX = Math.Sqrt(array.Average(point => Math.Pow(point.WorldX - centerX, 2)));
        var scaleY = Math.Sqrt(array.Average(point => Math.Pow(point.WorldY - centerY, 2)));

        if (!double.IsFinite(scaleX) || !double.IsFinite(scaleY) || scaleX < 1e-8 || scaleY < 1e-8)
        {
            error = "Reference points do not span both world axes.";
            return false;
        }

        var normal = new double[3, 3];
        var rhsX = new double[3];
        var rhsY = new double[3];

        foreach (var point in array)
        {
            var u = (point.WorldX - centerX) / scaleX;
            var v = (point.WorldY - centerY) / scaleY;
            var row = new[] { u, v, 1.0 };

            for (var rowIndex = 0; rowIndex < 3; rowIndex++)
            {
                rhsX[rowIndex] += row[rowIndex] * point.MapX;
                rhsY[rowIndex] += row[rowIndex] * point.MapY;

                for (var columnIndex = 0; columnIndex < 3; columnIndex++)
                    normal[rowIndex, columnIndex] += row[rowIndex] * row[columnIndex];
            }
        }

        if (!TrySolve3x3(normal, rhsX, out var mapXFit) ||
            !TrySolve3x3(normal, rhsY, out var mapYFit))
        {
            error = "Reference points are collinear or too close together to determine a stable 2D transform.";
            return false;
        }

        var a = mapXFit[0] / scaleX;
        var b = mapXFit[1] / scaleY;
        var c = mapXFit[2] - (mapXFit[0] * centerX / scaleX) - (mapXFit[1] * centerY / scaleY);
        var d = mapYFit[0] / scaleX;
        var e = mapYFit[1] / scaleY;
        var f = mapYFit[2] - (mapYFit[0] * centerX / scaleX) - (mapYFit[1] * centerY / scaleY);

        var residualSquares = 0.0;
        var maxError = 0.0;
        foreach (var point in array)
        {
            var predictedX = (a * point.WorldX) + (b * point.WorldY) + c;
            var predictedY = (d * point.WorldX) + (e * point.WorldY) + f;
            var distance = Math.Sqrt(
                Math.Pow(predictedX - point.MapX, 2) +
                Math.Pow(predictedY - point.MapY, 2));

            residualSquares += distance * distance;
            maxError = Math.Max(maxError, distance);
        }

        calibration = new MapCalibration
        {
            AffineA = a,
            AffineB = b,
            AffineC = c,
            AffineD = d,
            AffineE = e,
            AffineF = f,
            ReferencePointCount = array.Length,
            ReferenceRmsError = Math.Sqrt(residualSquares / array.Length),
            ReferenceMaxError = maxError,
            FitVersion = CurrentFitVersion,
            ReferencePoints = array
        };

        if (!calibration.IsValid)
        {
            calibration = null;
            error = "The fitted transform is singular or numerically invalid.";
            return false;
        }

        return true;
    }

    private static bool TrySolve3x3(double[,] matrix, double[] vector, out double[] solution)
    {
        solution = Array.Empty<double>();
        var augmented = new double[3, 4];

        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
                augmented[row, column] = matrix[row, column];
            augmented[row, 3] = vector[row];
        }

        for (var pivotColumn = 0; pivotColumn < 3; pivotColumn++)
        {
            var pivotRow = pivotColumn;
            var pivotMagnitude = Math.Abs(augmented[pivotRow, pivotColumn]);

            for (var candidate = pivotColumn + 1; candidate < 3; candidate++)
            {
                var magnitude = Math.Abs(augmented[candidate, pivotColumn]);
                if (magnitude > pivotMagnitude)
                {
                    pivotMagnitude = magnitude;
                    pivotRow = candidate;
                }
            }

            if (!double.IsFinite(pivotMagnitude) || pivotMagnitude < 1e-10)
                return false;

            if (pivotRow != pivotColumn)
            {
                for (var column = pivotColumn; column < 4; column++)
                    (augmented[pivotColumn, column], augmented[pivotRow, column]) =
                        (augmented[pivotRow, column], augmented[pivotColumn, column]);
            }

            var pivot = augmented[pivotColumn, pivotColumn];
            for (var column = pivotColumn; column < 4; column++)
                augmented[pivotColumn, column] /= pivot;

            for (var row = 0; row < 3; row++)
            {
                if (row == pivotColumn)
                    continue;

                var factor = augmented[row, pivotColumn];
                for (var column = pivotColumn; column < 4; column++)
                    augmented[row, column] -= factor * augmented[pivotColumn, column];
            }
        }

        solution = new[]
        {
            augmented[0, 3],
            augmented[1, 3],
            augmented[2, 3]
        };

        return solution.All(double.IsFinite);
    }
}
