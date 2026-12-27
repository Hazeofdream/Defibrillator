using UnityEngine;

namespace Defibrillator.Client
{
    /// <summary>
    /// How the right hand holds its paddle, relative to the view: x right, y up, z forward. The left hand mirrors it.
    /// The paddle's contact plate faces the way the palm does.
    /// </summary>
    internal struct PaddlePose
    {
        public Vector3 Position;
        public Vector3 Fingers;
        public Vector3 Palm;

        public static readonly PaddlePose Ready = new(new(0.115f, -0.155f, 0.4f), new(-0.15f, 0.45f, 0.85f), new(-0.75f, -0.45f, 0.45f));
        public static readonly PaddlePose Rub = new(new(0.0178f, -0.115f, 0.38f), new(0f, 0.5f, 0.866f), Vector3.left);
        public static readonly PaddlePose Charged = new(new(0.105f, -0.13f, 0.4f), new(-0.2f, 0.65f, 0.7f), new(-0.5f, -0.35f, 0.8f));
        public static readonly PaddlePose Zap = new(new(0.085f, -0.1f, 0.46f), new(-0.15f, 0.95f, 0.25f), new(-0.1f, -0.2f, 1f));
        public static readonly PaddlePose Lowered = new(new(0.17f, -0.48f, 0.3f), new(-0.1f, 0.1f, 1f), new(-1f, -0.2f, 0f));

        private PaddlePose(Vector3 position, Vector3 fingers, Vector3 palm)
        {
            Position = position;
            Fingers = fingers.normalized;
            Palm = Vector3.ProjectOnPlane(palm, Fingers).normalized;
        }

        public static PaddlePose Lerp(PaddlePose a, PaddlePose b, float t)
        {
            return new PaddlePose(Vector3.Lerp(a.Position, b.Position, t), Vector3.Slerp(a.Fingers, b.Fingers, t), Vector3.Slerp(a.Palm, b.Palm, t));
        }

        public PaddlePose Mirrored()
        {
            var mirror = new Vector3(-1f, 1f, 1f);
            return new PaddlePose(Vector3.Scale(Position, mirror), Vector3.Scale(Fingers, mirror), Vector3.Scale(Palm, mirror));
        }
    }
}
