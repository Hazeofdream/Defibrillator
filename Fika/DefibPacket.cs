using Defibrillator.Client;
using Fika.Core.Networking.LiteNetLib.Utils;

namespace Defibrillator.Fika
{
    public struct DefibPacket : INetSerializable
    {
        public int NetId;
        public DefibAction Action;
        public float ChargeSeconds;

        public readonly void Serialize(NetDataWriter writer)
        {
            writer.Put(NetId);
            writer.Put((byte)Action);
            writer.Put(ChargeSeconds);
        }

        public void Deserialize(NetDataReader reader)
        {
            NetId = reader.GetInt();
            Action = (DefibAction)reader.GetByte();
            ChargeSeconds = reader.GetFloat();
        }
    }
}
