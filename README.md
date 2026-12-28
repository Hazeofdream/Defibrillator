# Defibrillator

Defibrillator paddles for SPT 5.0 that revive downed teammates through Fika's revive system.

- **Hold fire** to charge the paddles by rubbing them together, and **let go** once they are charged to zap. Letting go
  early loses the charge.
- To back out of a full charge without zapping, open your inventory or put the paddles away before letting go.
- **Zapping anyone who is still up kills them outright**, teammates and bots alike. They are not downed first, and Fika's
  friendly fire setting does not stop it. A downed teammate within reach is always revived first.
- Every zap uses up one Rechargeable battery from your gear, whether or not it hits anyone. The server can change the
  item, or turn this off.
- Carry it in a special slot, your pockets or your rig, and bind it to a hotkey. Therapist sells it at loyalty level 2.

## Install

Extract `Defibrillator.zip` into the SPT folder of the server, **every player and the headless client**, all with the same
version. Fika must have revives turned on. Without Fika the paddles only work on bots.

## Settings

`SPT_Runtime/user/mods/Defibrillator/config.json` is created on the first server start. Restart the server and the game
after changing it.

| Setting | Default | |
|---|---|---|
| `ChargeSeconds` | 3 | How long charging takes (0.1 to 60) |
| `ReviveRange` | 2.5 | Reach in metres for reviving (0.5 to 10) |
| `KillRange` | 1 | Reach in metres for killing, about that of a knife (0.5 to 10) |
| `ConsumesItem` | true | Whether a zap needs an item and uses it up |
| `ConsumedItemId` | Rechargeable battery | Id of that item. It can be from a mod, but not one that stacks, like money or ammo |
| `TraderId` | Therapist | Who sells it; empty for nobody |
| `TraderLoyaltyLevel` | 2 | |
| `PriceRoubles` | 95000 | |

Paddle position, hand position, view bob and volume are in the game's F12 menu.

## Build

`dotnet build Defibrillator.proj` (add `-p:Deploy=true` to install it). See the comment in that file.
`tools/make_loops.py` makes the looping sounds from the original ones.
