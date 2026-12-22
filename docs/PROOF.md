# Proof in game: the crafting window

Version 1.0.2. Fill in **Result** with what you saw (and "pass" or "fail"). Results so far are from the versions they name; an empty
result is not tested yet.

**Before:** the server half is loaded, Waypoint has built the client half with the data patch, and the game was restarted.
The laser bench is the decoration *Vaal Thaumaturge's Crafting Bench*. Keep at least one item in the inventory
that is not a flask or a gem. For rows 23 to 54: a normal, a magic and a rare item, a unique, and a few of each currency.
Use items and orbs you can lose.

**Logs to keep:** `logs/live-gateway.log` (server) and `logs/nativemods-shim.log` (client) in the LocalExile folder, lines
with `vaalforged-crafting`. Waypoint sends the client log there (it sets `NATIVEMODS_LOG_PATH`). Only a game started
without Waypoint writes `Client/nativemods-host/nativemods-shim.log` instead. Lines are written at once, also while the game
runs, and every start adds to the same file: look at its end.

One use of the bench should give these lines (the client writes the first two in either order):

| Side | Line |
|---|---|
| client | `Crafting bench panel opened: sending BenchOpened.` |
| client | `Bench covered at once: the server's message opened it. Waiting for the server.` (Or `its panel was seen`: then the stock panel can be seen for one frame.) |
| server | `bench opened: OpenForge sent for session N.` |
| client | `Window placed: window ..., content ..., viewport (W, H).` W x H is the size of the game's picture in pixels; the window is 1600 high and 1600 * W / H wide. (A warning instead when the window is not where it should be.) |
| client | `Forge window shown for session N, X ms after the bench panel opened; the bench was covered Y ms before the answer.` (`NOT covered until then`: the cover failed.) |

Once after each load of the window: `Item art works: the game loaded the first one.` and `Inventory drawn: N of N items, M with art;
<item> at <where> in <the inventory>.` `Item art FAILED` or `was not drawn` means that the fix of the art does not work. Flasks
and gems have no art, so M can be less than N. Over a bench that is not the forge: `Forge window hidden: the server did not call this bench the
forge within 0.75 s.`

An item put on the altar gives `Drew <art path>, WxH cells, at <where> in <the place for it>.` in the client log, and a craft
gives `Craft N asked for: <currency> on field F of item I.` and `Craft N done: ...` or `Craft N refused: ...`. Fields count from
0, prefixes first. The server writes `<character>: crafted <currency> on item I: [before] -> [after]`. When the client says `The
server did not answer in time`, look in the server log for `<character>: ForgeRequest got no answer: <why>`.

X counts from the frame in which LECE sees the panel open, which can be one frame after the player sees it.

| # | Do | Expected | Result |
|---|---|---|---|
| 1 | Open the hideout's decoration list. | The laser bench is in it. | |
| 2 | Read its name in the list. | `VAALFORGED` | |
| 3 | Place it and hover over it. | The name reads `VAALFORGED`. (A wrong name here alone does not stop the work.) | |
| 4 | Move it, then leave the hideout and come back. | It stands where it was put and can still be used. | |
| 5 | Networking mode Lockstep: use the bench. | The window opens. Write down X from the log. | 0.2.0: the window opened, but it is not known in which networking mode (this row or row 6). |
| 6 | Networking mode Predictive: use the bench. | The window opens. Write down X from the log. | See row 5. |
| 7 | Look closely while it opens. | The stock panel is not seen at all, also the first time after a start. The window is empty for a moment. | 1.0.1: **fail**, one or two frames at each opening (recording, 60 fps). Fixed in 1.0.2: test again. |
| 8 | Look at the whole screen. Then, in windowed mode, resize the game window while the forge is open. | The window covers everything: stock panel, HUD, flasks, chat. The background is not cut off. The content is in the middle. After resizing it covers everything again within a second. Write down the resolution. | 0.2.0: **fail**, the right side was not covered (2000x1069). Fixed in 0.2.1: test again. |
| 9 | Click and right-click in many places of the window, also where the stock panel's buttons and the ground are. | The stock panel does not react and the character does not walk. | |
| 10 | Click an item in the window and look at the altar. | The art of that item, in its right proportions, centred, and as large as fits in a place 220x392 (prototype pixels at 1920x1080). | 0.2.0: **fail**, too small and not centred. Fixed in 0.2.1. 1.0.1: **fail**, no art at all. Fixed in 1.0.2: test again. |
| 11 | Hover over the item on the altar, then over items in **Your items**. | A tooltip over the window: on the altar name, base and modifiers; in the inventory base name and item level. | |
| 12 | Close and open the window again, put the item back on the altar and hover over it. | The tooltip is still over the window. | |
| 13 | Press the **Close** button. | Window and stock panel close; the character can walk. Server log: session closed. | |
| 14 | Open again, press Escape once; then once more, holding it for a second. | Window and stock panel close and the game menu does not open. A later separate press opens the menu. | |
| 15 | Open again, press **Crafting Bench**. | The window goes away and the stock bench under it works. It stays open; close it, use the bench again and the window opens. | 0.2.0: pass. |
| 16 | Open the window and make the character leave the bench (a movement key, if one works). | Window and stock panel close, or the character cannot move while it is open. Which? | |
| 17 | Open the window, run `/mod_reload vaalforged-crafting`. | The window closes and the stock panel stays open. Close it, use the bench again and the window opens. | |
| 18 | Place a different crafting bench and use it. | In a hideout the first time the window lies over it for 0.75 seconds, then the stock bench is there; from the second time on no window. Server log: `it is not the forge's`, with its hash. | |
| 19 | Go to another area and back, or log out and in, then use the laser bench. | The window opens as before; the HUD is intact. | |
| 20 | Open the window and leave the hideout with it open, if the game allows it (for example a portal or logout by key). | The window is gone in the next area. Client log: `Forge window hidden: the player left the area.` or `the crafting bench panel closed.` If there is no way to leave, write that. | |
| 21 | Open the window, press Enter for chat, then Escape. | Not known: write down whether the chat opens and can be seen, whether Escape closes the chat or the window, and what a second Escape does. | |
| 22 | Turn the client half off (Waypoint), restart, use the laser bench. | Login works and the stock bench opens. | |
| 23 | Open the window and look at all of it. | As the prototype: headings, six dark plates with "No item", "Place an item here", your inventory, ten orbs, "Step 1". No text runs out of its place or over other text. | |
| 24 | Look at **Your items**. | Every item is in its cell as in the real inventory, art inside its cells, on dark cells with thin lines, no boxes or buttons over it. Flasks and gems have only a border. | 1.0.1: **fail**, a red button in every cell and no art. Fixed in 1.0.2: test again. |
| 25 | Click items of different sizes at all four corners of the inventory. | The clicked one goes on the altar and turns dark in the inventory. | |
| 26 | Drag an item to the altar; drag another one next to it. | The altar lights up while dragging. The first is put on it, the second is not. | |
| 27 | Click the altar. | It is empty again and the fields say "No item". | |
| 28 | Put a rare item on it and select each field. | An orange line around the plate and a glowing socket; the usual orb is selected and lies in the bench's socket; the list on the right fills within a moment. | |
| 29 | Click a line of the list, turn the mouse wheel over it, click it again. | Its tiers open, the list scrolls (nothing else zooms or scrolls), the tiers close. | |
| 30 | Move the mouse over the orbs. | The text below tells what each does and, in red, why it cannot be used now. | |
| 31 | Press **Forge** with a Chaos Orb. | Only that field changes and flashes; the others stay as they were; the count goes down by one; a line says what happened. The item's real tooltip shows the same modifiers. | 1.0.1: **fail**, no craft was answered. Fixed in 1.0.2: test again. |
| 32 | Press the space bar once, then hold it for three seconds. | One craft for each press, none for holding. The character does nothing. | |
| 33 | Select the Vaal Orb and hold the space bar; let go; press it once more after a second. | "Corrupt", then "Corrupt?" and nothing is used while holding. The second press corrupts the item: everything turns dark, "Corrupted". | |
| 34 | Use each of the other currencies where it fits: Transmutation, Augmentation, Regal, Exalted, Alteration, Conflict, Divine, Annulment. | Each does what its text says, on the selected field only. A new modifier takes the first empty field of its side. | |
| 35 | Put on a unique item, then an unidentified one. | It lies on the altar, dark plates without text, the reason in red. | |
| 36 | Put on an item with a fractured or protected modifier. | A lock on its socket. | |
| 37 | Put on an item with a long modifier, and a jewel. | The text is smaller or on more lines but stays on its plate. A jewel has two fields per side. | |
| 38 | Resize the game window with an item on the altar. | Everything moves together; the clicks still hit what is under the mouse. | |
| 39 | Use the last orb of a kind. | It turns dark, none is selected, "You have none left." | |
| 40 | Open and close the window ten times and craft for some minutes. | No errors or repeated warnings in the client log; the game does not get slower. | |
| 41 | Press on an item in **Your items**, move the mouse a little (it may leave the cell, not the item), release. Do it five times with different items. Then press **Close** and move the mouse without a button. | Each time the item goes on the altar. After closing the character does not walk or attack by itself. | |
| 42 | Press on an item, release over another one; then press on one, press Escape while holding, release, and open the window again. | Nothing is put on the altar. After opening, moving the mouse does not light the altar, and the character does not walk. | |
| 43 | Double-click **Forge** with a Vaal Orb. | It says "Corrupt?" and the item is not corrupted. | |
| 44 | Craft with one orb and leave the mouse on another one. | What the craft did is the first line, above the text about the orb under the mouse. | |
| 45 | Windowed mode, 1600x1000 (16:10): open the window, then make it wider and narrower while it is open. | Headings, plates and lists are whole at both edges, the clicks hit, and at 16:9 it looks as in row 23 again. | |
| 46 | Windowed mode, 1024x768 (4:3): use the bench. Then open the window at 16:9 and make the game window that narrow. | The stock bench is there and works. Client log: `The screen, 1024x768, is narrower than 16:10: the stock bench stays.`, once each time. | |
| 47 | Select a field and look at **Possible modifiers** at once. | "Loading..." for a moment, then the list. Clicking the field several times meanwhile changes nothing. | |
| 48 | Use an Orb of Annulment on the first of two or more prefixes, then press the space bar again. | The others move up, no field is selected, "Select one prefix or suffix field.", and the second press uses nothing. A click on a field makes the orb usable again. | |
| 49 | Have no Orb of Augmentation, but a Regal Orb. Put on a magic item with one modifier and select an empty field of the other side. | No orb is selected, "You have none left." | |
| 50 | Open a family of **Possible modifiers**, scroll down and use a Chaos Orb. | After a short "Loading..." the family is open and the list is where it was. | |
| 51 | Use Vaal Orbs on basic jewels until one becomes unique (rare). | The altar and **Your items** show the art of the unique jewel. If the client log says `LECE knows no art for the unique item`, the picture of the base stays. | |
| 52 | Only if you have an older build of one half: use the bench with halves of different versions. | The stock bench stays. Server log: `bench opened by a client of contract 2, this is 3: the stock bench stays.` (or 3 and 2 the other way round, and then the window is seen for 0.75 seconds first). | |
| 53 | Click the laser bench twice quickly. Wait three seconds with the window open. | The window opens once and stays; it does not go away by itself. | |
| 54 | Press **Crafting Bench**, then click the laser bench in the world again, if it can be reached beside the panel. | The stock panel stays; the window does not cover it. | |
