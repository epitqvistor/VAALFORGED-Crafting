namespace Vaalytics.Mods.Forge.Client;

/// <summary>The item each orb is, to draw its art. The server's tests compare this with what it takes from the bag.</summary>
internal static class OrbItems
{
    public static string MetadataId(ForgeCurrency currency) => "Metadata/Items/Currency/" + currency switch
    {
        ForgeCurrency.Transmutation => "CurrencyUpgradeToMagic",
        ForgeCurrency.Augmentation => "CurrencyAddModToMagic",
        ForgeCurrency.Regal => "CurrencyUpgradeMagicToRare",
        ForgeCurrency.Exalted => "CurrencyAddModToRare",
        ForgeCurrency.Alteration => "CurrencyRerollMagic",
        ForgeCurrency.Chaos => "CurrencyRerollRare",
        ForgeCurrency.Conflict => "CurrencyConflictOrb",
        ForgeCurrency.Divine => "CurrencyModValues",
        ForgeCurrency.Annulment => "CurrencyRemoveMod",
        ForgeCurrency.Vaal => "CurrencyCorrupt",
        _ => throw new ArgumentOutOfRangeException(nameof(currency)),
    };
}
