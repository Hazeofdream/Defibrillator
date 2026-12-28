using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;

namespace Defibrillator.Client
{
    /// <summary>What the paddles do to someone whose heart is still beating.</summary>
    public static class LethalZap
    {
        // How far off the crosshair a body may be, in metres.
        private const float AimTolerance = 0.4f;

        internal static Player FindTarget(Player attacker, Vector3 origin, Vector3 direction, float range)
        {
            Player best = null;
            float bestMiss = AimTolerance;
            foreach (Player player in Singleton<GameWorld>.Instance.AllAlivePlayersList)
            {
                if (player == null || player.ProfileId == attacker.ProfileId || !player.HealthController.IsAlive)
                {
                    continue;
                }

                PlayerBones bones = player.PlayerBones;
                float miss = Mathf.Min(GetMiss(origin, direction, bones.Head.position, range),
                    GetMiss(origin, direction, bones.Ribcage.position, range),
                    GetMiss(origin, direction, bones.Pelvis.position, range));
                if (miss < bestMiss)
                {
                    best = player;
                    bestMiss = miss;
                }
            }

            return best;
        }

        /// <summary>How far off the crosshair a body part is, or infinity when it is out of reach or behind something.</summary>
        public static float GetMiss(Vector3 origin, Vector3 direction, Vector3 bodyPart, float range)
        {
            Vector3 toBody = bodyPart - origin;
            float along = Mathf.Clamp(Vector3.Dot(toBody, direction), 0f, range);

            // A body on the ground is partly in it, so look a little above.
            return toBody.magnitude > range ||
                   Physics.Linecast(origin, bodyPart + Vector3.up * 0.15f, LayersMaskController.HighPolyWithTerrainMask)
                ? float.PositiveInfinity
                : (toBody - direction * along).magnitude;
        }

        /// <summary>Only works on the machine that controls the victim.</summary>
        public static void Kill(Player victim, Player attacker)
        {
            var health = victim.ActiveHealthController;
            if (health == null || !health.IsAlive || health.DamageCoeff <= 0f)
            {
                return;
            }

            DamageInfo damage = CreateDamage(victim, attacker, 1000f);
            victim.ApplyDamageInfo(damage, EBodyPart.Chest, damage.BodyPartColliderType, 0f);
            if (health.IsAlive)
            {
                health.Kill(damage.DamageType);
            }
        }

        public static DamageInfo CreateDamage(Player victim, Player attacker, float amount)
        {
            Item weapon = attacker.HandsController?.Item;
            Vector3 chest = victim.PlayerBones.Ribcage.position;
            Vector3 direction = (chest - attacker.PlayerBones.Ribcage.position).normalized;
            return new DamageInfo
            {
                DamageType = EDamageType.Blunt, // the game only credits a kill for the damage types enemies deal
                Damage = amount,
                BodyPartColliderType = EBodyPartColliderType.RibcageUp,
                HitPoint = chest,
                HitNormal = -direction,
                Direction = direction,
                Player = Singleton<GameWorld>.Instance.GetAlivePlayerBridgeByRaidID(attacker.RaidId),
                Weapon = weapon.IsDefib() ? weapon : null,
            };
        }
    }
}
