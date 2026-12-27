using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Defibrillator.Client;
using EFT;
using Fika.Core.Main.Components;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking.LiteNetLib;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Defibrillator.Fika
{
    [BepInPlugin("com.hazeofdream.defibrillator.fika", "Defibrillator Fika", "1.0.0")]
    [BepInDependency("com.hazeofdream.defibrillator", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.fika.core", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(Plugin.FikaHeadless, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class FikaPlugin : BasePlugin, IDefibNetwork
    {
        // How far off the crosshair a body may be, in metres.
        private const float AimTolerance = 0.7f;

        private static ManualLogSource _log;

        public override void Load()
        {
            _log = Log;
            // Headless registers the packet too: Fika rejects packets the host does not know.
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(
                e => e.Manager.RegisterPacket<DefibPacket>(OnPacket));

            if (FikaBackendUtils.IsHeadless)
            {
                return;
            }

            DefibManager.Network = this;
            new ObservedLateUpdatePatch().Enable();
            if (!FikaRevive.IsSupported)
            {
                _log.LogError("This version of Fika revives players differently, the defibrillator cannot revive anyone");
            }
        }

        public void Send(DefibAction action, float chargeSeconds)
        {
            var manager = FikaGlobals.NetworkManager;
            if (manager == null)
            {
                return;
            }

            var packet = new DefibPacket { NetId = manager.NetId, Action = action, ChargeSeconds = chargeSeconds };
            manager.SendData(ref packet, DeliveryMethod.ReliableOrdered, true);
        }

        private static void OnPacket(DefibPacket packet)
        {
            if (!FikaBackendUtils.IsHeadless && CoopHandler.TryGetCoopHandler(out var coop) &&
                coop.Players.TryGetValue(packet.NetId, out var player))
            {
                DefibManager.OnRemoteAction(player, packet.Action, packet.ChargeSeconds);
            }
        }

        public Player FindDowned(Vector3 origin, Vector3 direction, float range)
        {
            if (!CoopHandler.TryGetCoopHandler(out var coop))
            {
                return null;
            }

            Player best = null;
            float bestMiss = AimTolerance;
            foreach (FikaPlayer player in coop.HumanPlayers)
            {
                if (player is not ObservedPlayer observed || !FikaRevive.CanRevive(observed))
                {
                    continue;
                }

                // The ragdoll moves away from the player object, so aim at the chest bone.
                Vector3 body = observed.PlayerBones.Ribcage.position;
                Vector3 toBody = body - origin;
                float along = Mathf.Clamp(Vector3.Dot(toBody, direction), 0f, range);
                float miss = (toBody - direction * along).magnitude;
                if (toBody.magnitude > range || miss > bestMiss ||
                    Physics.Linecast(origin, body + Vector3.up * 0.15f, LayersMaskController.HighPolyWithTerrainMask))
                {
                    continue;
                }

                best = observed;
                bestMiss = miss;
            }

            return best;
        }

        public void Revive(Player target)
        {
            try
            {
                // They may have bled out or been picked up while the battery was being used up.
                if (target is ObservedPlayer observed && FikaRevive.CanRevive(observed))
                {
                    FikaRevive.Revive(observed, GamePlayerOwner.MyPlayer.GetComponent<GamePlayerOwner>());
                }
            }
            catch (Exception ex)
            {
                _log.LogError($"Revive failed: {ex}");
            }
        }
    }

    internal sealed class ObservedLateUpdatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(ObservedPlayer), "LateUpdate");

        [PatchPostfix]
        private static void Postfix(ObservedPlayer __instance)
        {
            if (!__instance.IsAI)
            {
                PaddleHands.PoseThirdPerson(__instance);
            }
        }
    }
}
