# Maintaining VAALFORGED

## Check on every LocalExile update: hidden stash tabs

`PlayerForgeWorld.PayableIn` (`Server/PlayerForgeWorld.cs`) counts the orbs a craft can be paid with. Its test for a tab
that never pays is a copy of a private rule inside `AccountStash.Pay` (LocalExile
`src/GameServer.Gateway/Saves/AccountStash.cs`): hidden tabs, folders, and tabs with a hidden parent up to four levels up.
`AccountStash.CountOf` counts those tabs, and `PayCurrency` can then take nothing and still succeed.

Compare the two on every LocalExile update.

If they drift, the second guard inside the payment is what stops free crafts: `PayAndReplace` counts all the orbs before and
inside the transaction and undoes the craft unless exactly one is gone. Do not remove it.

## Check on every LECE update and after a change of the messages: the wire

    dotnet build mods/vaalforged-crafting/Client -c Release
    python tools/wire-check/check.py

It sends one sample of every message, and every currency, through the LECE host that is installed, loaded the way the game
loads it. The unit tests cannot replace it: in the game LECE has its own copy of System.Text.Json and does not see attributes
such as `[JsonConverter]` or `[JsonPropertyName]` on the mod's records. So the records must have none. A new message or member needs a
sample in `tools/wire-check/Probe.cs`.

The host is found with `pathOfExileClient` in the workspace's `vaalytics.config.json`, or give `--host`. It is copied to a
temporary folder, never changed. Without a host the check says `SKIPPED` and succeeds.
