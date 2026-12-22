# Changelog

## 1.0.2 - 2026-12-22

Fixes from the first test of 1.0.1 in the game. Both halves must be of this version: with an older one on either side the stock
bench stays, with a line in the server log.

- A craft is answered. In the game LECE sends the currency as a number, and the server read only its name and dropped every
  craft without a word. It now reads both.
- The server log says why a message of a client got no answer. For each player it takes at most 20 such lines in
  30 seconds; a craft or payment that fails is always logged.
- Item art is drawn: in the inventory, on the altar and on the orbs. The small layout file of each art began with
  `<DEFINITIONS>`, which the game's parser refuses, so none was made. Each art now also has its own id, because LECE refuses a
  second one of the same id on the altar.
- The inventory is the window's own: dark cells with thin lines and the items on them. LECE's item grid put a stock button in
  every cell. Clicks, dragging to the altar, borders, tooltips and the shade of the item on the altar work as before.
- The stock bench is not seen before the window. In a hideout the window covers the bench at once, still empty, and waits for
  the server. If the server does not say within 0.75 seconds that this bench opens the window, the stock bench comes, and that
  bench is not covered again until the server says so. A second click on the bench while it is open changes nothing, neither
  under the window nor under the stock panel.
- Item art that the game did not load is tried again in the next area, not at every look.
- The altar and the inventory show the art of a unique item. A jewel that a Vaal Orb turned into a unique one kept the picture
  of its base, against what 1.0.1 says below.
- New lines in the client log say whether art, inventory and cover worked.
- Not tested in game yet.

## 1.0.1 - 2026-12-22

Fixes from the final review. Both halves must be of this version or later: with an older one on either side the stock bench
stays, with a line in the server log.

- A selected field never gets a dearer orb because the usual one ran out: with no Orb of Augmentation left nothing is
  selected, instead of a Regal Orb.
- After an Orb of Annulment no field is selected. The modifiers after the removed one move up, so a second press could remove
  one that was never chosen. The orb stays selected for the next field.
- An item that cannot be shown empties the altar and is logged, instead of being asked for again and again.
- The altar shows the new art when a Vaal Orb turns a jewel into another item. (Only when its base changes; unique ones: 1.0.2.)
- The list of possible modifiers keeps its open families and its place after a craft on the same field, and clicks on the
  field while it loads send nothing.
- Any error while reading the settings gives the defaults and a line in the log.
- The texts of the orbs no longer name a chance that is a setting, or a number of fields, and say where a modifier is added.
- Not tested in game yet.

## 1.0.0 - 2026-12-22

First release candidate. The code is that of 0.8.1.

- The Vaal Thaumaturge's Crafting Bench, named VAALFORGED, opens a full-screen crafting window in the hideout.
- One orb changes one chosen prefix or suffix: Transmutation, Augmentation, Regal, Exalted, Alteration, Chaos, Divine,
  Annulment and Conflict (which moves the modifier one tier up or down). A Vaal Orb corrupts the whole item.
- For weapons, armour, rings, amulets, belts and basic jewels in the inventory. Orbs are paid from the inventory, then the
  stash, and are saved together with the changed item.
- A list shows what the selected field can roll, with chances and tiers.
- The stock bench stays available from the window. Screens of 16:10 and wider.
- For LocalExile 0.9.1-beta and LECE 1.8.0 or later.
- The unit tests and the LECE 1.8.0 validation pass; in the game only the window opening and its Crafting Bench button have
  been seen (0.2.0).

## 0.8.1 - 2026-12-22

- A click on an item in the window counts also when the mouse moves a little between press and release. LECE's inventory grid
  took such a release from the game, so nothing was selected and the game could go on as if the button were held.
- On 16:10 screens all of the window is visible: what stands at the edges moves in. On narrower ones (4:3) the stock bench
  stays, with a line in the log.
- An item in the window is drawn again only when something of it that is drawn changed, and art that was made is used again, so
  crafting no longer adds windows that LECE keeps until the mod is unloaded.
- A Vaal Orb is confirmed only from half a second after the first press on, so a double-click does not corrupt.
- The result of a craft is shown also while the mouse rests on another orb.
- A page of the possible modifiers that does not come is asked for again, twice by itself and then with a click on the field; the
  list says "Loading..." meanwhile.
- A drag ends when the window is hidden. After a failure the next opening builds the panels again, and a missing part of
  LECE's grid is only a warning.
- Not tested in game yet.

## 0.8.0 - 2026-12-22

- The full crafting window: the inventory, the altar with the item and its tooltip, a plate for each prefix and suffix
  (three or four per side), the ten currencies with their counts and what they do or why they cannot be used, and the list
  of what can roll on the selected field with its chances.
- An item goes on the altar by a click or by dragging it there; a click on the altar takes it back.
- The Forge button and the space bar use the selected orb. A press of the space bar is one craft however long it is held,
  and a Vaal Orb asks once more ("Corrupt?").
- When the server does not answer within five seconds the window asks for the item again; it never repeats a craft.
- The window also closes when the connection is lost. When it fails it goes away and the stock bench stays.
- Currencies are sent by name. LECE would send them as numbers, which the server refuses.
- Not tested in game yet.

## 0.7.3 - 2026-12-22

- The window's state never picks an orb the player did not choose: when the chosen one cannot go on after a craft, or a
  refused one is clicked, none is selected. Selecting a field still picks the usual orb.
- No craft is sent between clicking an item or the altar and the server's answer. Nothing changes in game.

## 0.7.2 - 2026-12-22

- A craft is undone when the server's payment did not take exactly one orb. With orbs only in a removed stash tab the
  payment takes nothing and still succeeds; until now only the count before it (0.6.1) prevented a free craft.
- The server's log line of a craft names the character.

## 0.7.1 - 2026-12-22

- The window's state empties the altar when the answer to a craft carries no item, as the server means it. Nothing changes
  in game.

## 0.7.0 - 2026-12-22

- Client groundwork, not used by the window yet: the state of the window (the item on the altar, the selected field and
  currency, the second click a Vaal Orb asks for, the orbs spent and the hint texts). Nothing changes in game.

## 0.6.1 - 2026-12-22

- An orb is counted only when a craft can be paid with it. Orbs left in a removed stash tab, which the server never takes,
  are no longer counted.
- A craft that was paid is always answered as done, also when the item cannot be shown afterwards; then the altar is
  emptied and the reason is in the server's log.
- The server logs each craft in one line: the currency, the item's id and its modifiers before and after.

## 0.6.0 - 2026-12-22

- The server can craft: it takes an item for the altar, lists its fields and what each currency would do, and uses one
  orb on one field. The orb is paid from the inventory first, then the stash, and is saved together with the changed item
  before the result is told: either both happen or neither. The window does not ask for it yet, so nothing changes in game.
- An item that cannot be forged is shown with the reason. Stolen, reserved and mercenary items are refused, and so is
  what another mod refuses for that orb.
- Two modifier families the game words alike are listed with the name of their best tier (the Shaper's and the Crusader's
  maximum Mana on body armour).

## 0.5.0 - 2026-12-22

- Server groundwork, not used by the window yet: the list of modifiers a field can roll, by family and tier, with the
  chances the orb usable on that field really has. Nothing changes in game.
- A range of negative values is written with one sign, "-(36-45)" instead of "(-45--36)".

## 0.4.1 - 2026-12-22

- The rules corrupt with the game's own Vaal Orb and all its outcomes: only corrupted, a white socket coloured, a
  corrupted implicit, a reroll into a rare, or a unique jewel. Jewels and quivers can be corrupted too. Before, they used
  a different rule that the orb outside the window does not follow. Still not used by the window; nothing changes in game.

## 0.4.0 - 2026-12-22

- Server groundwork, not used by the window yet: the rules by which one currency changes one chosen prefix or suffix, or
  gives the reason why it cannot. Nothing changes in game.
- An item with an explicit modifier that is neither a prefix nor a suffix is refused.

## 0.3.1 - 2026-12-22

- The open window no longer allocates memory on every frame while it watches for a resized game window.
- An item whose place in the window has no size is reported in the log instead of being drawn as a single dot.
- Untested in game.

## 0.3.0 - 2026-12-22

- Server groundwork, not used by the window yet: an item is read as prefix and suffix fields with their locks, tiers and
  texts, and items that cannot be forged are refused with a reason. Nothing changes in game.

## 0.2.1 - 2026-12-22

Fixes from the first test in game; not tested in game again yet.

- The window covers the whole screen and its content is centred at every screen shape. Before, it was always 2560 UI units
  wide, so on a wider screen the right side stayed uncovered.
- The window follows when the game window is resized while it is open.
- The item is drawn as large as fits, in its proportions and centred. Before, it kept its texture's size in a corner.
- Flasks and gems are skipped when the item to show is chosen: their textures can hold several pictures.

## 0.2.0 - 2026-12-22

- Using the laser bench in the hideout opens a full-screen window over the stock crafting panel. It shows the first item
  of the inventory as a proof; there is no crafting yet.
- Close and Escape close the window and the bench; Crafting Bench shows the stock panel.
- The laser bench is called VAALFORGED (client data patch).
- Untested in game.

## 0.1.0 - 2026-12-22

- Project skeleton and the server-client wire contract. No game behaviour yet; untested in game.
