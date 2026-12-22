# VAALFORGED

A crafting window on a hideout bench. You put an item on the altar, choose one prefix or suffix field and use one orb on
that field only.

**Test status: 1.0.2 was used in the game: the window, the item art, an Exalted Orb and an Orb of Annulment worked. The other
orbs pass the unit tests but have not been tried in the game yet. Try it with items you can lose.**

## Placing the bench

Place the *Vaal Thaumaturge's Crafting Bench* (the laser bench) from the hideout decoration list and use it. This mod
renames it to VAALFORGED. If you already use this bench skin, it opens VAALFORGED as soon as the mod is installed.

The normal crafting bench stays available: press **Crafting Bench** in the window, or use any other bench skin. A player
without the LECE client half gets the stock panel, and so does one whose client half and server half do not fit together
(both must be 1.0.2 or later).

In a hideout the window lies over every crafting bench at once and waits for the server. Over another bench skin it goes away
after 0.75 seconds; the next time that bench opens without it.

After **Crafting Bench** the stock panel stays open. Close it before you use the bench again: only then the window opens. The
same goes for a reload of the mod while the window is open.

## Using the window

- Click an item in the window, or drag it to the altar. Click the altar to take it off. The item never leaves your
  inventory.
- Select a field. The window picks a usual orb for it if the one selected cannot be used there. Check which orb is
  selected, then press **Forge** or the space bar.
- **Possible modifiers** lists what the orb usable on the field can roll and how often. Click a line for its tiers.
- The window never takes another orb because one ran out. If the selected one cannot be used any more, none is selected.
- A new modifier takes the first empty field of its side. When one is removed, those after it move up; so after an Orb of
  Annulment no field is selected and you choose the next one yourself.
- **Close** and Escape close the window and the bench.

## What each orb does

| Field | Currency | Item | Effect |
|---|---|---|---|
| Empty | Orb of Transmutation | normal | becomes magic, adds a modifier to the first empty field of that side |
| Empty | Orb of Augmentation | magic | adds a modifier to the first empty field of that side |
| Empty | Regal Orb | magic | becomes rare, adds a modifier to the first empty field of that side |
| Empty | Exalted Orb | rare | adds a modifier to the first empty field of that side |
| Filled | Orb of Alteration | magic | rerolls the field (it can roll the same modifier again) |
| Filled | Chaos Orb | rare | rerolls the field (it can roll the same modifier again) |
| Filled | Divine Orb | magic, rare | rerolls the values, same tier |
| Filled | Orb of Annulment | magic, rare | removes the modifier; the item keeps its rarity |
| Filled | Orb of Conflict | magic, rare | one tier up or one tier down (50% each, see Settings) |
| Whole item | Vaal Orb | normal, magic, rare | corrupts it; no more forging |

- **Orb of Conflict works differently here.** Outside the window it keeps its normal effect on Eldritch implicits. Here it
  moves the tier of the selected modifier. It is refused on a modifier that is already at its best tier for the item level,
  and on modifiers that do not roll by chance (bench-crafted and essence-only ones). It is refused on basic jewels too,
  because their modifiers have one tier. A downgrade at the lowest tier uses the orb and changes nothing.
- **Vaal Orb** is the game's own orb with its own outcomes, and it may turn a jewel into a unique one. The window asks for a
  second press before it uses it.
- Fractured modifiers are locked. "Prefixes Cannot Be Changed" and "Suffixes Cannot Be Changed" lock those fields for the
  field currencies.
- "Cannot Roll Attack Modifiers" and "Cannot Roll Caster Modifiers" limit only adding and rerolling. Annulment and Conflict
  still work on the field you choose.
- Memory Strands have no effect here and are not spent.

## Cost

Each try costs one orb, taken from the inventory first, then the stash. A refused craft costs nothing. Orbs in public stash
tabs, merchant tabs included, are used too, as the game does at vendors. Orbs left in hidden (removed) tabs are neither
counted nor used.

## What the window takes

Weapons, armour (shields and quivers included), rings, amulets, belts and basic jewels from your inventory.

It refuses, with a reason:

- unique, unidentified and mirrored items, and items that no currency can change;
- other item types: maps, flasks, gems, cluster jewels, Abyss jewels and so on;
- items with more than four prefix or four suffix places;
- stolen, reserved and mercenary items, and items offered in a trade;
- an orb that another mod or the server refuses for the item, or that is switched off in the settings.

A corrupted item can be looked at but not forged.

## Screens

The window needs a screen of 16:10 or wider. On a narrower one (4:3, 5:4) it does not open and the stock crafting panel
stays. Flasks and gems in the bag show no picture.

## Settings

| Setting | Default | Meaning |
|---|---|---|
| `benchHash` | 2794751436 (the laser bench) | the bench that opens the window |
| `conflictUpgradeChance` | 0.5 | the chance that an Orb of Conflict raises the tier |
| `enabledCurrencies` | all ten | the orbs the window accepts |

`settings.json` in the mod folder declares them. Your own values go in LocalExile's `data/mods/vaalforged-crafting.json`
(Waypoint writes it from its settings form). When the settings cannot be read, the defaults apply and the server log says why.
The window does not tell players the chance of Orb of Conflict.

## For server owners and other mods

- Every paid craft writes one line to the server log: character, currency, item id, and the modifiers before and after.
- `GameEvents.ResolveCurrencyCrafted` is not raised for a craft in the window.
- A mod that vetoes an orb only through `CurrencyUse.Refusal` is not asked. `GameEvents.CurrencyRefusal`, read
  through `FirstCurrencyRefusal`, is.

## Supported versions

LocalExile 0.9.1-beta and LECE 1.8.0 or later (below 2.0.0), client builds 3.29.3c and 3.29.3d.
