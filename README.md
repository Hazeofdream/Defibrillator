# Defibrillator

Defibrillator paddles for SPT 5.0 that revive downed teammates through Fika's revive system.

- **Fire** charges the paddles by rubbing them together; **fire** again zaps.
- **Alt-fire** discharges them without using a battery.
- Every zap uses up one Rechargeable battery from your gear, whether or not it hits anyone.
- Carry it in a special slot, your pockets or your rig, and bind it to a hotkey. Therapist sells it at loyalty level 2.

## Install

Extract `Defibrillator.zip` into the SPT folder of the server, **every player and the headless client**. Fika must have
revives turned on. Without Fika the paddles work, but there is nobody to revive.

## Settings

`SPT_Runtime/user/mods/Defibrillator/config.json` is created on the first server start. Restart the server and the game
after changing it.

| Setting | Default | |
|---|---|---|
| `ChargeSeconds` | 3 | How long charging takes (0.1 to 60) |
| `ReviveRange` | 2.5 | Reach in metres (0.5 to 10) |
| `TraderId` | Therapist | Who sells it; empty for nobody |
| `TraderLoyaltyLevel` | 2 | |
| `PriceRoubles` | 95000 | |

Paddle position, hand position, view bob and volume are in the game's F12 menu.

## Build

`dotnet build Defibrillator.proj` (add `-p:Deploy=true` to install it). See the comment in that file.
