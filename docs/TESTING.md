# In-game test: VAALFORGED 1.0.2

An Exalted Orb and an Orb of Annulment worked in the game; the other orbs have not been tried there yet. Do the first part in one session. Use items and orbs you can lose, and
make the first crafts with cheap ones: magic items with Alteration and Augmentation, normal items with Transmutation.

Before you start: the server half is loaded, Waypoint has built the client half, and the game was restarted. Both halves must
be 1.0.2 or later; otherwise only the stock bench opens and the server log says `a client of contract`. Have a normal,
a magic and a rare item and a few cheap orbs in the inventory. Write down anything that differs. The log files and the
lines to look for are in [PROOF.md](PROOF.md).

## First: does the window work

| # | Do | What should happen | Result |
|---|---|---|---|
| 1 | Place the laser bench (Vaal Thaumaturge's Crafting Bench, shown as VAALFORGED) and use it. | The window covers the whole screen, content in the middle. The stock bench is not seen before it. | |
| 2 | Look at all of it. | Headings, six plates, your inventory and ten orbs. No text leaves its place or lies over other text. | |
| 3 | Look at **Your items**. | Each item is in its own cell, as in the real inventory. The cells are dark with thin lines, and there are no boxes or buttons over them. Items and orbs have their pictures. | |
| 4 | Press on an item, move the mouse a little without leaving the item, release. Try it with several items. | Each time that item goes on the altar. | |
| 5 | Press **Close**, then move the mouse without pressing anything. | Window and bench close. The character does not walk or attack by itself. | |
| 6 | Open again, put a magic item on the altar, select a filled field. | The field is outlined, an orb is selected, **Possible modifiers** fills within a moment and its text fits. | |
| 7 | Write down how many Alterations you have. Press **Forge** once with an Alteration. | Only the selected field changes. The count is one lower. The item's tooltip shows the same modifiers. | |
| 8 | Press the space bar once, then hold it for three seconds. | One craft for each press, none while holding. The character does nothing. | |
| 9 | Press Escape. | Window and bench close. The game menu does not open. | |
| 10 | Write down the item's modifiers and the orb count. Log out and in again. | The item and the orbs are exactly as you left them. | |

If 1, 3, 4, 5 or 7 fails, stop and report it with the two log files.

## Then: everything else

| # | Do | What should happen | Result |
|---|---|---|---|
| 11 | Use each orb once where it fits: Transmutation, Augmentation, Regal, Exalted, Alteration, Chaos, Conflict, Divine, Annulment. | Each does what its text says, on the selected field only, and costs one orb. After Annulment no field is selected, the orb still is, and pressing **Forge** again does nothing until you choose a field. | |
| 12 | Keep one kind of orb both in the inventory and in the stash and craft until the inventory has none, then once more. | The inventory orbs go first, then the stash ones. | |
| 13 | Try a refused craft: an orb on the wrong rarity, and a unique item on the altar. | A reason is shown. No orb is used. | |
| 14 | Put a fractured item on the altar and try to change the fractured field. | It has a lock and cannot be changed. | |
| 15 | Put a rare basic jewel on the altar. | Two prefix and two suffix fields. Conflict is refused. | |
| 16 | Corrupt an item with a Vaal Orb. Then corrupt another with a double-click on **Forge**. | The first press says "Corrupt?", the second corrupts and ends forging. A double-click alone does not corrupt. | |
| 17 | Log out with the window open and an item on the altar, then log in. | The item is in the inventory as it was. | |
| 18 | With the window open, walk away or leave the area, if the game lets you. | The window closes. | |
| 19 | Die with the window open, if the game gives you a way. | The window closes. | |
| 20 | Use the bench in Lockstep networking mode, then in Predictive. | The window opens in both. | |
| 21 | Play once at 16:9 and once on an ultrawide screen or window. | All of the window is visible and covers the screen; clicks hit what is under the mouse. | |
| 22 | With the window open, run `/mod_reload vaalforged-crafting`, close the stock panel and use the bench again. Do the same with **Crafting Bench** instead of the command. | The window closes and the stock panel stays open. The window opens again only after the stock panel was closed. | |
| 23 | Run `/mod_disable vaalforged-crafting` and use the bench. Then run `/mod_enable vaalforged-crafting` (the choice lasts across restarts). | Disabled: the stock bench only. Enabled: the window again. | |

[PROOF.md](PROOF.md) has the finer checks: hover text, dragging, resizing, chat and 4:3 screens.
