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

        internal static void Update()
        {
            Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
            Local = Get(player);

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

        internal static void OnFire()
        {
            HeldDefib defib = Local;
            if (!defib.CanUse)
            {
                return;
            }

            if (defib.Phase == DefibPhase.Ready)
            {
                if (FindBattery(defib.Player) == null)
                {
                    NotificationManager.DisplayWarningNotification("The defibrillator needs a rechargeable battery");
                    return;
                }

                float seconds = DefibSettings.Current.ChargeSeconds;
                defib.StartCharge(seconds);
                Network?.Send(DefibAction.Charge, seconds);
            }
            else if (defib.Phase == DefibPhase.Charged)
            {
                Zap(defib);
            }
        }

        internal static void OnAltFire()
        {
            if (Local.Phase is DefibPhase.Charging or DefibPhase.Charged)
            {
                Local.Cancel();
                Network?.Send(DefibAction.Cancel, 0f);
            }
        }

        private static void Zap(HeldDefib defib)
        {
            Player player = defib.Player;
            Item battery = FindBattery(player);
            if (battery == null)
            {
                NotificationManager.DisplayWarningNotification("The defibrillator needs a rechargeable battery");
                OnAltFire();
                return;
            }

            Transform camera = player.CameraPosition;
            Player target = Network?.FindDowned(camera.position, camera.forward, DefibSettings.Current.ReviveRange);
            defib.Zap();
            Network?.Send(DefibAction.Zap, 0f);

            // The revive waits for the battery, so a refused removal never gives a free one.
            var controller = player.InventoryController;
            var removal = ItemManipulator.Remove(battery, controller, true);
            if (removal.Failed)
            {
                Plugin.Log.LogError($"Could not use up the battery: {removal.Error}");
                return;
            }

            controller.TryRunNetworkTransaction(removal, new Action<IResult>(result =>
            {
                if (!result.Succeed)
                {
                    Plugin.Log.LogError($"Could not use up the battery: {result.Error}");
                }
                else if (target != null)
                {
                    Network?.Revive(target);
                }
            }));
        }

        private static Item FindBattery(Player player)
        {
            return player.InventoryController.Inventory.Equipment.GetAllItems()
                .FirstOrDefault(item => item.TemplateId.ToString() == GameExtensions.BatteryTemplate);
        }
    }
}
