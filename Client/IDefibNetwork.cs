using EFT;
using UnityEngine;

namespace Defibrillator.Client
{
    public enum DefibAction : byte
    {
        Charge,
        Cancel,
        Zap
    }

    /// <summary>Implemented by the Fika add-on; without it there is nobody to revive.</summary>
    public interface IDefibNetwork
    {
        void Send(DefibAction action, float chargeSeconds);

        Player FindDowned(Vector3 origin, Vector3 direction, float range);

        void Revive(Player target);
    }
}
