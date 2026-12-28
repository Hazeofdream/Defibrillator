using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;

namespace Defibrillator.Client
{
    /// <summary>Tracks every defibrillator that is in someone's hands.</summary>
    public static class DefibManager
    {
        public static IDefibNetwork Network { get; set; }

        /// <summary>The one in your own hands, or null.</summary>
        internal static HeldDefib Local { get; private set; }

        private static readonly Dictionary<int, HeldDefib> Held = new();

        // Your zap, once the item it needs is used up and until its paddles arrive.
        private static HeldDefib _zapping;

        internal static void Update()
        {
            Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
            Local = Get(player);

            // A menu that opens while fire is held swallows the release.
            if (Local?.Phase is DefibPhase.Charging or DefibPhase.Charged && IsInterrupted)
            {
                Discharge();
            }

            foreach (var (id, defib) in Held.ToArray())
            {
                if (defib.Player == null)
                {
                    Held.Remove(id);
                    defib.Release();
                }
                else if (Get(defib.Player) == defib)
                {
                    defib.Update(Time.deltaTime);
                }
            }

            if (_zapping != null && (_zapping.HasReached || _zapping != Local))
            {
                HeldDefib defib = _zapping;
                _zapping = null;
                if (defib.HasReached && defib.Player != null)
                {
                    Hit(defib.Player);
                }
            }
        }

        /// <summary>The defibrillator in a player's hands, or null.</summary>
        internal static HeldDefib Get(Player player)
        {
            if (player == null)
            {
                return null;
            }

            int id = player.GetInstanceID();
            var controller = player.HandsController.As<Player.UsableItemController>();
            Held.TryGetValue(id, out HeldDefib defib);
            if (defib != null && controller != null && defib.Controller.Pointer == controller.Pointer)
            {
                return defib;
            }

            if (defib != null)
            {
                Held.Remove(id);
                defib.Release();
            }

            if (controller == null || !controller.Item.IsDefib())
            {
                return null;
            }

            defib = new HeldDefib(player, controller);
            if (!defib.IsValid)
            {
                return null;
            }

            Held[id] = defib;
            DefibSounds.Play(DefibSound.Deploy, defib);
            return defib;
        }

        /// <summary>Another player did something with theirs.</summary>
        public static void OnRemoteAction(Player player, DefibAction action, float chargeSeconds)
        {
            HeldDefib defib = Get(player);
            switch (action)
            {
                case DefibAction.Charge:
                    defib?.StartCharge(chargeSeconds);
                    break;
                case DefibAction.Cancel:
                    defib?.Cancel();
                    break;
                case DefibAction.Zap:
                    defib?.Zap();
                    break;
            }
        }

        private static bool IsInterrupted => !Local.CanUse || Cursor.visible || !Application.isFocused;

        internal static void OnFire()
        {
            HeldDefib defib = Local;
            if (!defib.CanUse || defib.Phase != DefibPhase.Ready)
            {
                return;
            }

            if (!TryFindConsumable(defib.Player, out _))
            {
                return;
            }

            float seconds = DefibSettings.Current.ChargeSeconds;
            defib.StartCharge(seconds);
            Network?.Send(DefibAction.Charge, seconds);
        }

        internal static void OnFireReleased()
        {
            if (Local.Phase == DefibPhase.Charged && !IsInterrupted)
            {
                Zap(Local);
            }
            else if (Local.Phase is DefibPhase.Charging or DefibPhase.Charged)
            {
                Discharge();
            }
        }

        private static void Discharge()
        {
            Local.Cancel();
            Network?.Send(DefibAction.Cancel, 0f);
        }

        private static void Zap(HeldDefib defib)
        {
            Player player = defib.Player;
            if (!TryFindConsumable(player, out Item consumable))
            {
                Discharge();
                return;
            }

            defib.Zap();
            Network?.Send(DefibAction.Zap, 0f);

            if (consumable == null)
            {
                _zapping = defib;
                return;
            }

            // The effect waits for the item, so a refused removal never gives a free one.
            var controller = player.InventoryController;
            var removal = ItemManipulator.Remove(consumable, controller, true);
            if (removal.Failed)
            {
                Plugin.Log.LogError($"Could not use up {consumable.TemplateId}: {removal.Error}");
                return;
            }

            controller.TryRunNetworkTransaction(removal, new Action<IResult>(result =>
            {
                if (!result.Succeed)
                {
                    Plugin.Log.LogError($"Could not use up {consumable.TemplateId}: {result.Error}");
                }
                else
                {
                    _zapping = defib;
                }
            }));
        }

        private static void Hit(Player player)
        {
            Transform camera = player.CameraPosition;
            DefibSettings settings = DefibSettings.Current;

            // Someone who can be saved comes before anyone standing next to them.
            Player downed = Network?.FindDowned(camera.position, camera.forward, settings.ReviveRange);
            if (downed != null)
            {
                Network.Revive(downed);
                return;
            }

            Player living = LethalZap.FindTarget(player, camera.position, camera.forward, settings.KillRange);
            if (living == null)
            {
                return;
            }

            if (Network != null)
            {
                Network.Kill(living);
            }
            else
            {
                LethalZap.Kill(living, player);
            }
        }

        /// <summary>Tells the player when it is missing. Finds null when a zap uses nothing up.</summary>
        private static bool TryFindConsumable(Player player, out Item consumable)
        {
            consumable = null;
            string id = DefibSettings.Current.ConsumedItemId;
            if (!DefibSettings.Current.ConsumesItem)
            {
                return true;
            }

            consumable = player.InventoryController.Inventory.Equipment.GetAllItems()
                .FirstOrDefault(item => item.TemplateId.ToString() == id);
            if (consumable == null)
            {
                NotificationManager.DisplayWarningNotification($"The defibrillator needs one {new MongoID(id).LocalizedName()}");
            }

            return consumable != null;
        }
    }
}
