using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>Fits PPV = K*(D/sqrt(Q))^-alpha by ordinary least squares in log-log space.</summary>
public static class VibrationRegression
{
    public const string Source =
        "Lee et al. 2005 TunDesign4 test-blast vibration feedback; square-root scaled-distance site law";

    public static VibrationRegressionResult Fit(IEnumerable<VibrationTestRecord> source)
    {
        List<VibrationTestRecord> rows = [.. source.Where(r => r.DistanceM > 0 && r.ChargePerDelayKg > 0 && r.MeasuredPpvMms > 0)];
        if (rows.Count < 3)
        {
            return Invalid(rows.Count, "At least three positive test-blast records are required.");
        }

        double[] x = [.. rows.Select(r => Math.Log(r.DistanceM / Math.Sqrt(r.ChargePerDelayKg)))];
        double[] y = [.. rows.Select(r => Math.Log(r.MeasuredPpvMms))];
        double meanX = x.Average();
        double meanY = y.Average();
        double sxx = x.Sum(value => Math.Pow(value - meanX, 2));
        if (sxx <= 1e-12) return Invalid(rows.Count, "Test records need more than one scaled distance.");

        double slope = x.Zip(y).Sum(pair => (pair.First - meanX) * (pair.Second - meanY)) / sxx;
        double intercept = meanY - slope * meanX;
        double alpha = -slope;
        double k = Math.Exp(intercept);
        double sst = y.Sum(value => Math.Pow(value - meanY, 2));
        double sse = x.Zip(y).Sum(pair =>
        {
            double fitted = intercept + slope * pair.First;
            return Math.Pow(pair.Second - fitted, 2);
        });
        double rSquared = sst <= 1e-12 ? 1.0 : Math.Max(0, 1.0 - sse / sst);

        if (!double.IsFinite(k) || !double.IsFinite(alpha) || k <= 0 || alpha <= 0)
        {
            return Invalid(rows.Count, "The fitted attenuation is not physically usable; review the test records.");
        }

        return new VibrationRegressionResult
        {
            IsValid = true,
            RecordCount = rows.Count,
            SiteConstantK = Math.Round(k, 3),
            AttenuationAlpha = Math.Round(alpha, 4),
            RSquared = Math.Round(rSquared, 4),
            Message = "Site constants fitted from verified test-blast records; engineer approval is required before use."
        };
    }

    private static VibrationRegressionResult Invalid(int count, string message) => new()
    {
        IsValid = false,
        RecordCount = count,
        Message = message
    };
}
