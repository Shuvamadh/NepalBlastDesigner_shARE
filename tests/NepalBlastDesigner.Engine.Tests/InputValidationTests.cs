using System.Globalization;
using System.Reflection;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-40: DesignEngine.Validate rejects impossible values (NaN, Infinity, values outside the hard
// limits in InputLimits) with a message that names the input; typical ranges are advice, not limits.
internal static class InputValidationTests
{
    private static DesignInput Baseline() => TestInputs.Compact(CutMethod.BurnParallel);

    private static PropertyInfo Property(string key) =>
        key.StartsWith(DesignInputGuide.ExplosivePrefix, StringComparison.Ordinal)
            ? typeof(ExplosiveProduct).GetProperty(key[DesignInputGuide.ExplosivePrefix.Length..])!
            : typeof(DesignInput).GetProperty(key)!;

    private static void Set(DesignInput input, string key, double value)
    {
        PropertyInfo p = Property(key);
        object target = key.StartsWith(DesignInputGuide.ExplosivePrefix, StringComparison.Ordinal) ? input.ExplosiveSnapshot : input;
        p.SetValue(target, p.PropertyType == typeof(int) ? (object)(int)Math.Round(value) : value);
    }

    /// <summary>Errors that name this input ("&lt;Label&gt; must be ...").</summary>
    private static List<string> ErrorsFor(DesignInput input, string key)
    {
        string label = DesignInputGuide.Find(key)!.Label;
        return DesignEngine.Validate(input).Errors.Where(e => e.StartsWith(label + " must be ", StringComparison.Ordinal)).ToList();
    }

    public static void DefaultsAndTemplatesAreValid()
    {
        foreach ((string name, DesignInput input) in new (string, DesignInput)[]
        {
            ("DesignInput defaults", new DesignInput()),
            ("Compact parallel", TestInputs.Compact(CutMethod.BurnParallel)),
            ("Compact wedge", TestInputs.Compact(CutMethod.Wedge))
        }.Concat(NepalDesignTemplateCatalog.Templates.Select(t => ($"template {t.Id}", t.Build()))))
        {
            List<string> errors = DesignEngine.Validate(input).Errors;
            Check.That(errors.Count == 0, $"{name} must validate with no errors: {string.Join(" | ", errors)}");
        }
    }

    public static void LimitsMatchInputsAndGuide()
    {
        foreach (InputLimit limit in InputLimits.Entries)
        {
            Check.That(DesignInputGuide.Find(limit.Key) is not null, $"{limit.Key}: no DesignInputGuide entry");
            PropertyInfo? p = limit.Key.StartsWith(DesignInputGuide.ExplosivePrefix, StringComparison.Ordinal)
                ? typeof(ExplosiveProduct).GetProperty(limit.Key[DesignInputGuide.ExplosivePrefix.Length..])
                : typeof(DesignInput).GetProperty(limit.Key);
            Check.That(p is not null && (p.PropertyType == typeof(double) || p.PropertyType == typeof(int)), $"{limit.Key}: not a numeric DesignInput/ExplosiveProduct property");
            Check.That(!string.IsNullOrWhiteSpace(limit.Reason), $"{limit.Key}: no reason");
            Check.That(limit.Min <= limit.Max, $"{limit.Key}: minimum above maximum");
            InputUse use = DesignInputGuide.Find(limit.Key)!.Use;
            Check.That(use is not (InputUse.Retired or InputUse.Workflow or InputUse.RecordOnly), $"{limit.Key}: {use} inputs are only checked for NaN/Infinity, they get no range");
        }
        List<string> duplicate = InputLimits.Entries.GroupBy(l => l.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Check.That(duplicate.Count == 0, "Duplicate limits: " + string.Join(", ", duplicate));
    }

    public static void ImpossibleValuesAreRejectedByName()
    {
        foreach (InputLimit limit in InputLimits.Entries)
        {
            string label = DesignInputGuide.Find(limit.Key)!.Label;
            bool isInt = Property(limit.Key).PropertyType == typeof(int);
            double step = isInt ? 1 : 0.0001;

            if (!isInt)
            {
                foreach (double bad in new[] { double.PositiveInfinity, double.NegativeInfinity })
                {
                    DesignInput input = Baseline();
                    Set(input, limit.Key, bad);
                    Check.That(ErrorsFor(input, limit.Key).Count > 0, $"{limit.Key} = {bad} was accepted (expected an error naming '{label}')");
                }
                DesignInput nan = Baseline();
                Set(nan, limit.Key, double.NaN);
                Check.That((ErrorsFor(nan, limit.Key).Count == 0) == limit.AllowsNaN, $"{limit.Key}: NaN handling does not match AllowsNaN = {limit.AllowsNaN}");
            }

            List<double> outside = [];
            List<double> inside = [];
            if (limit.AllowedValues is not null)
            {
                outside.AddRange([1, limit.AllowedValues.Max() + 1, limit.AllowedValues.Max() + 25]);
                inside.AddRange(limit.AllowedValues);
            }
            else
            {
                if (!double.IsNegativeInfinity(limit.Min))
                {
                    outside.Add(limit.MinInclusive ? limit.Min - step : limit.Min);
                    inside.Add(limit.MinInclusive ? limit.Min : limit.Min + step);
                }
                if (!double.IsPositiveInfinity(limit.Max))
                {
                    outside.Add(limit.MaxInclusive ? limit.Max + step : limit.Max);
                    inside.Add(limit.MaxInclusive ? limit.Max : limit.Max - step);
                }
                if (limit.AllowsZero) inside.Add(0);
            }
            foreach (double value in outside)
            {
                DesignInput input = Baseline();
                Set(input, limit.Key, value);
                List<string> errors = ErrorsFor(input, limit.Key);
                Check.That(errors.Count > 0, $"{limit.Key} = {value.ToString(CultureInfo.InvariantCulture)} was accepted (expected an error naming '{label}')");
                Check.That(errors[0].Contains("(entered ") && errors[0].EndsWith(")."), $"{limit.Key}: message format is wrong: {errors[0]}");
            }
            foreach (double value in inside)
            {
                DesignInput input = Baseline();
                Set(input, limit.Key, value);
                List<string> errors = ErrorsFor(input, limit.Key);
                Check.That(errors.Count == 0, $"{limit.Key} = {value.ToString(CultureInfo.InvariantCulture)} was rejected: {string.Join(" | ", errors)}");
            }
        }
    }

    public static void EveryNumericInputRejectsNaNAndInfinity()
    {
        List<string> accepted = [];
        foreach (InputGuideEntry entry in DesignInputGuide.Entries)
        {
            PropertyInfo p = Property(entry.Key);
            if (p.PropertyType != typeof(double)) continue;
            InputLimit? limit = InputLimits.Find(entry.Key);
            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                if (double.IsNaN(bad) && limit is { AllowsNaN: true }) continue;
                DesignInput input = Baseline();
                Set(input, entry.Key, bad);
                if (ErrorsFor(input, entry.Key).Count == 0) accepted.Add($"{entry.Key}={bad}");
            }
        }
        Check.That(accepted.Count == 0, "Accepted NaN/Infinity: " + string.Join(", ", accepted));

        // Message wording: label, rule, entered value with unit.
        DesignInput density = Baseline();
        density.ExplosiveSnapshot.Density = -5;
        Check.That(DesignEngine.Validate(density).Errors.Contains("Explosive density must be greater than 0 and at most 3000 (entered -5 kg/m3)."), "density message wording");
        DesignInput angle = Baseline();
        angle.DominantDipAngleDeg = 120;
        Check.That(DesignEngine.Validate(angle).Errors.Any(e => e.StartsWith("Dominant dip angle (DA) must be between 0 and 90 (inclusive), or left blank (entered 120 deg).")), "dip angle message wording");
    }
}
