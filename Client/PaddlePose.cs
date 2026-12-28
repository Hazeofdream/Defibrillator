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

        /// <summary>How much higher the left hand is.</summary>
        public float LeftRaise;

        public static readonly PaddlePose Ready = new(new(0.115f, -0.155f, 0.4f), new(-0.15f, 0.45f, 0.85f), new(-0.75f, -0.45f, 0.45f));
        public static readonly PaddlePose Rub = new(new(0.0178f, -0.115f, 0.38f), new(0f, 0.5f, 0.866f), Vector3.left);
        public static readonly PaddlePose Zap = new(new(0.09f, -0.13f, 0.64f), new(-0.4f, 0.6f, 0.7f), new(-0.1f, -0.6f, 0.8f), 0.04f);
        public static readonly PaddlePose Lowered = new(new(0.17f, -0.48f, 0.3f), new(-0.1f, 0.1f, 1f), new(-1f, -0.2f, 0f));

        private PaddlePose(Vector3 position, Vector3 fingers, Vector3 palm, float leftRaise = 0f)
        {
            Position = position;
            Fingers = fingers.normalized;
            Palm = Vector3.ProjectOnPlane(palm, Fingers).normalized;
            LeftRaise = leftRaise;
        }

        public static PaddlePose Lerp(PaddlePose a, PaddlePose b, float t)
        {
            return new PaddlePose(Vector3.Lerp(a.Position, b.Position, t), Vector3.Slerp(a.Fingers, b.Fingers, t),
                Vector3.Slerp(a.Palm, b.Palm, t), Mathf.Lerp(a.LeftRaise, b.LeftRaise, t));
        }

        public PaddlePose Mirrored()
        {
            var mirror = new Vector3(-1f, 1f, 1f);
            return new PaddlePose(Vector3.Scale(Position, mirror) + Vector3.up * LeftRaise, Vector3.Scale(Fingers, mirror), Vector3.Scale(Palm, mirror));
        }
    }
}
