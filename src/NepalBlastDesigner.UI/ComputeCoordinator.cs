using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

internal sealed class ComputeCoordinator
{
    public ComputeCoordinatorResult Compute(DesignInput input)
    {
        ValidationResult validation = DesignEngine.Validate(input);
        if (!validation.IsValid) return ComputeCoordinatorResult.Invalid(validation);
        return ComputeCoordinatorResult.Computed(DesignEngine.Calculate(input), validation);
    }
}

internal sealed class ComputeCoordinatorResult
{
    private ComputeCoordinatorResult(BlastDesign? design, ValidationResult validation)
    {
        Design = design;
        Validation = validation;
    }

    public BlastDesign? Design { get; }
    public ValidationResult Validation { get; }
    public bool IsValid => Validation.IsValid && Design is not null;

    public static ComputeCoordinatorResult Invalid(ValidationResult validation) => new(null, validation);

    public static ComputeCoordinatorResult Computed(BlastDesign design, ValidationResult validation) => new(design, validation);
}
