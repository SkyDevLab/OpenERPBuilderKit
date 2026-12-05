using OpenERPBuilderKit.Core.Domain;

namespace OpenERPBuilderKit.Modules.Inventory.Domain;

public sealed class UnitOfMeasure : EntityBase
{
    private UnitOfMeasure()
    {
    }

    public UnitOfMeasure(string name, string abbreviation, int precision)
    {
        Update(name, abbreviation, precision);
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string Abbreviation { get; private set; } = string.Empty;

    public int Precision { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string name, string abbreviation, int precision)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InventoryDomainException("Unit of measure name is required.");
        }

        if (string.IsNullOrWhiteSpace(abbreviation))
        {
            throw new InventoryDomainException("Unit of measure abbreviation is required.");
        }

        if (precision is < 0 or > QuantityPrecisionValidator.MaxSupportedPrecision)
        {
            throw new InventoryDomainException(
                $"Unit of measure precision must be between 0 and {QuantityPrecisionValidator.MaxSupportedPrecision}.");
        }

        Name = name.Trim();
        Abbreviation = abbreviation.Trim();
        Precision = precision;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
