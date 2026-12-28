using EFT;
using UnityEngine;

namespace Defibrillator.Client
{
    public enum DefibAction : byte
    {
        Charge,
        Cancel,
        Zap,
        Kill
    }

    /// <summary>Implemented by the Fika add-on; without it there is nobody to revive and every bot is your own.</summary>
    public interface IDefibNetwork
    {
        void Send(DefibAction action, float chargeSeconds);

        Player FindDowned(Vector3 origin, Vector3 direction, float range);

        void Revive(Player target);

        void Kill(Player target);
    }
}
