using System.Globalization;
using GameServer.Core.Protocol.Instance;

namespace Forge.Server.Tests;

[Collection(GameDataCollection.Name)]
public class ModTextTests(GameFixture game)
{
    string Line(string mod, params int[] values) => Assert.Single(game.Text.Lines(game.Mod(mod), values));

    [GameDataFact]
    public void ModText_Lines()
    {
        Assert.Equal("+70 to maximum Life", Line("IncreasedLife5", 70));
        Assert.Equal("18% reduced Attribute Requirements", Line("ReducedLocalAttributeRequirements1", -18));
        Assert.Equal("Adds 3 to 7 Physical Damage", Line("LocalAddedPhysicalDamage2", 3, 7));
    }

    [GameDataFact]
    public void ModText_Handlers()
    {
        // The game keeps these values per minute, in hundredths, tenths of a metre, milliseconds and so on.
        Assert.Equal("Regenerate 0.3% of Mana per second", Line("BaseManaRegenerationInfluence1_____", 18));
        Assert.Equal("Regenerate 0.55% of Life per second", Line("JunMaster2LifeRegeneration1", 33));
        Assert.Equal("2.35% of Physical Attack Damage Leeched as Life", Line("LifeLeechPermyriadLocalSuffix1", 235));
        Assert.Equal("+0.2 metres to Weapon Range", Line("LocalIncreasedMeleeWeaponRangeEssence6", 2));
        Assert.Equal("You gain Onslaught for 6 seconds when Hit", Line("OnslaughtWhenHitNewEssence1", 6000));
        Assert.Equal("6% increased Mana Reservation Efficiency of Skills", Line("ReducedManaReservationCostEssence5", -3));
        Assert.Equal("+12% chance to Suppress Spell Damage", Line("JunMaster2SpellDodgePercentage1", 8));
        Assert.Equal("+3 to maximum Fortification", Line("FortifyEffectEssence1", 15));
        // The same modifier in the old and the present unit: a fifth of a percent.
        Assert.Equal(Line("IntMasterFireLeechPermyriadCrafted", 20), Line("IntMasterFireLeechCrafted_", 100));
        Assert.Equal(Line("StrMasterLifeLeechPermyriadCrafted1", 20), Line("StrMasterLifeLeechCrafted1", 1));
    }

    /// <summary>Handlers that only mark a stat for the client and change no value.</summary>
    static readonly string[] Markers = ["canonical_stat"];

    [GameDataFact]
    public void ModText_EveryHandlerOfAnItemModifier_IsKnown()
    {
        // Mods.dat domains of the modifiers equipment and jewels hold: items, crafted, jewels, delve, veiled and unveiled.
        int[] domains = [1, 9, 10, 16, 26, 28, 42];
        var used = game.Items.Mods.All.Where(m => m.GenerationType is ItemRolls.Prefix or ItemRolls.Suffix && domains.Contains(m.Domain))
            .SelectMany(m => m.Stats).Select(s => game.Descriptions.For(s.Name)).OfType<StatDescriptions.Description>()
            .SelectMany(d => d.Variants).SelectMany(v => v.Handlers).Select(h => h.Name).Distinct().ToList();
        Assert.Contains("negate", used);
        Assert.Empty(used.Except(ModText.Handlers.Keys).Except(Markers));
        Assert.Empty(Markers.Except(used).Concat(Markers.Intersect(ModText.Handlers.Keys)));
    }

    [GameDataFact] // The game's own way of writing it, not "(-45--36)".
    public void ModText_RangeOfNegativeValues_HasOneSign()
    {
        var ranges = game.Items.Mods.All.Where(m => m.GenerationType is ItemRolls.Prefix or ItemRolls.Suffix)
            .Select(game.Text.Range).ToList();
        Assert.Contains("-(36-45) Physical Damage taken from Attack Hits", ranges);
        Assert.DoesNotContain(ranges, r => r.Contains("(-") && r.Contains("--"));
    }

    [GameDataFact]
    public void ModText_OneLinePerDescription()
    {
        Assert.Equal(2, game.Text.Lines(game.Mod("JunMaster2IncreasedManaAndRegen1"), [28, 120]).Count);
        // Written as one text with a line break in the game's file.
        Assert.Equal(2, game.Text.Lines(game.Mod("JunMasterVeiledTriggerSocketedSpellOnSkillUse_"), [4000]).Count);
    }

    [GameDataFact]
    public void ModText_Range()
    {
        Assert.Equal("+(70-84) to maximum Life", game.Text.Range(game.Mod("IncreasedLife5")));
        Assert.Equal("(1-2)% reduced Physical Damage taken over time", game.Text.Range(game.Mod("DelveJewelPhysicalDamageOverTimeTaken1")));
        Assert.Equal("18% reduced Attribute Requirements", game.Text.Range(game.Mod("ReducedLocalAttributeRequirements1")));
    }

    [GameDataFact]
    public void ModText_IgnoresTheServersCulture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
        try { Assert.Equal("Regenerate 0.3% of Mana per second", Line("BaseManaRegenerationInfluence1_____", 18)); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [GameDataFact]
    public void ModText_EveryModifierThatRolls_HasText()
    {
        var classes = game.Items.All.Where(t => t.Supported && t.Cluster is null && ItemDrops.EquipmentClasses.Contains(t.Class))
            .DistinctBy(t => (t.ModDomain, string.Join(' ', t.Tags.Order())));
        var mods = classes.SelectMany(t => Enum.GetValues<ItemInfluence>().SelectMany(i => game.Rolls.Pool(t, 86, i))).Select(p => p.Mod).Distinct().ToList();
        Assert.True(mods.Count > 2000);
        foreach (var mod in mods)
        {
            var texts = game.Text.Lines(mod, mod.MaxValues()).Append(game.Text.Range(mod)).ToList();
            Assert.True(texts.Count > 1, $"{mod} has no text.");
            Assert.All(texts, t => Assert.True(t.Length > 0 && !t.Contains('{') && !t.Contains('\\'), $"{mod}: {t}"));
        }
    }
}
