using System;
using System.Collections.Generic;
using EFT;
using RootMotion.FinalIK;
using UnityEngine;

namespace Defibrillator.Client
{
    /// <summary>
    /// Puts the paddles where <see cref="HeldDefib"/> wants them and both hands on them. The rangefinder's own
    /// animations keep running underneath but are never seen.
    /// </summary>
    public static class PaddleHands
    {
        // Paddle centre to wrist, in metres.
        private const float AlongGrip = -0.015f;
        private const float OutOfPalm = 0.04f;
        private const float BehindFingers = 0.128f;

        // How far each finger joint is bent from straight, in degrees, to close around the grip.
        private static readonly float[] FingerCurl = { 22f, 135f, 150f };
        private const float ThumbSwing = 35f;

        // One solver pass leaves the wrist a few centimetres off in an arm that the FOV step has squashed.
        private const int SquashedSolves = 4;

        // How far a shoulder moves, in metres, when the arm is too short for the zap's reach.
        private const float MinLean = 0.005f;
        private const float MaxLean = 0.25f;

        private const float ThirdPersonDistance = 60f;

        private static readonly Dictionary<Transform, Hand> Hands = new();
        private static readonly IKSolverLimb[] Solvers = new IKSolverLimb[2];
        private static readonly Vector3[] SolverWeights = new Vector3[2];

        private static HeldDefib _defib;
        private static int _posedFrame = -1;
        private static int _finishedFrame = -1;
        private static float _bobPhase;
        private static float _bobAmount;
        private static bool _failed;

        /// <summary>First person, step 1: after the game posed your body for the frame.</summary>
        internal static void PoseFirstPerson(HeldDefib defib) => Guard(() =>
        {
            _defib = defib;
            _posedFrame = Time.frameCount;
            Bob(defib.Player);
            PlacePaddles();
            Grip(1);
        });

        /// <summary>Step 2: again just before the FOV step, as the game's batched arm IK ran in between.</summary>
        internal static void BeforeFov()
        {
            if (_posedFrame != Time.frameCount || _finishedFrame == Time.frameCount)
            {
                return;
            }

            _finishedFrame = Time.frameCount;
            Guard(() =>
            {
                PlacePaddles();
                Grip(1);
            });
        }

        /// <summary>Step 3: the FOV step squashes the arms and paddles, so the hands need to find the paddles again.</summary>
        internal static void AfterFov()
        {
            if (_posedFrame == Time.frameCount && _finishedFrame == Time.frameCount)
            {
                Guard(() =>
                {
                    _defib.Left.Transform.localPosition = _defib.Left.PosedLocalPosition;
                    _defib.Right.Transform.localPosition = _defib.Right.PosedLocalPosition;
                    Grip(SquashedSolves);
                });
            }
        }

        /// <summary>Other players, after Fika posed their body for the frame.</summary>
        public static void PoseThirdPerson(Player player) => Guard(() =>
        {
            HeldDefib defib = DefibManager.Get(player);
            LimbIK[] limbs = player._limbs;
            if (defib == null || limbs == null || limbs.Length < 2 || !player.IsVisible ||
                !player.HealthController.IsAlive || TooFar(player))
            {
                return;
            }

            Vector3 left = limbs[0].solver.bone1.transform.position, right = limbs[1].solver.bone1.transform.position;
            Vector3 forward = Vector3.Cross(Vector3.ProjectOnPlane(right - left, Vector3.up), Vector3.up).normalized;
            if (forward == Vector3.zero)
            {
                return;
            }

            Quaternion view = Quaternion.LookRotation(forward);
            Vector3 origin = (left + right) / 2f + view * new Vector3(0f, 0.05f, 0.02f);
            foreach (Paddle paddle in new[] { defib.Left, defib.Right })
            {
                Place(paddle, defib.GetPose(paddle), origin, view);
                Hold(limbs[paddle.IsLeft ? 0 : 1], paddle, 1, false);
            }
        });

        internal static void Release(HeldDefib defib)
        {
            foreach (Hand hand in Hands.Values)
            {
                hand?.ResetShoulder();
            }

            Hands.Clear();
            if (_defib != defib)
            {
                return;
            }

            _defib = null;
            _posedFrame = -1;
            for (int i = 0; i < Solvers.Length; i++)
            {
                if (Solvers[i] != null)
                {
                    SetWeights(Solvers[i], SolverWeights[i]);
                    Solvers[i] = null;
                }
            }
        }

        private static bool TooFar(Player player)
        {
            Camera camera = Camera.main;
            return camera != null && (camera.transform.position - player.Position).sqrMagnitude > ThirdPersonDistance * ThirdPersonDistance;
        }

        private static void PlacePaddles()
        {
            Transform camera = _defib.Player.CameraPosition;
            float bob = _bobAmount * Plugin.ViewBob.Value;
            Vector3 offset = Plugin.HandsOffset.Value + new Vector3(
                Mathf.Sin(_bobPhase) * 0.014f * bob,
                Mathf.Cos(_bobPhase * 2f) * 0.009f * bob + Mathf.Sin(Time.time * 1.4f) * 0.002f, 0f);
            Vector3 origin = camera.position + camera.rotation * offset;
            Place(_defib.Left, _defib.GetPose(_defib.Left), origin, camera.rotation);
            Place(_defib.Right, _defib.GetPose(_defib.Right), origin, camera.rotation);
        }

        private static void Place(Paddle paddle, PaddlePose pose, Vector3 origin, Quaternion view)
        {
            Vector3 thumb = Vector3.Cross(pose.Palm, pose.Fingers) * (paddle.IsLeft ? -1f : 1f);
            paddle.Transform.SetPositionAndRotation(origin + view * pose.Position, view * Quaternion.LookRotation(pose.Palm, thumb));
            paddle.PosedLocalPosition = paddle.Transform.localPosition;
        }

        private static void Grip(int solves)
        {
            LimbIK[] limbs = _defib.Player._limbs;
            if (limbs == null || limbs.Length < 2)
            {
                return;
            }

            Hold(limbs[0], _defib.Left, solves, true);
            Hold(limbs[1], _defib.Right, solves, true);
        }

        /// <param name="firstPerson">
        /// Lets the shoulder lean in, and leaves the solver at zero weight so the game's later IK batch does not move the arm.
        /// </param>
        private static void Hold(LimbIK limb, Paddle paddle, int solves, bool firstPerson)
        {
            IKSolverLimb solver = limb.solver;
            Transform wrist = solver.bone3.transform;
            Hand hand = GetHand(wrist, solver.bone1.transform, paddle.IsLeft);
            if (hand == null)
            {
                return;
            }

            // Paddle axes: +Z the way the palm faces, +Y towards the thumb.
            Quaternion held = paddle.Transform.rotation;
            Vector3 palm = held * Vector3.forward;
            Vector3 thumb = held * Vector3.up;
            Vector3 fingers = held * (paddle.IsLeft ? Vector3.left : Vector3.right);
            Vector3 tweak = Plugin.WristOffset.Value;

            var weights = new Vector3(solver.IKPositionWeight, solver.IKRotationWeight, solver.maintainRotationWeight);
            int index = paddle.IsLeft ? 0 : 1;
            if (firstPerson && Solvers[index] == null)
            {
                Solvers[index] = solver;
                SolverWeights[index] = weights;
            }

            Vector3 grip = palm * (OutOfPalm - tweak.y) + fingers * (BehindFingers - tweak.z) - thumb * (AlongGrip + tweak.x);
            solver.IKPosition = paddle.Transform.position - grip;
            solver.IKRotation = Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(hand.Basis);
            SetWeights(solver, new Vector3(1f, 1f, 0f));
            hand.ResetShoulder();
            for (int i = 0; i < solves; i++)
            {
                solver.Update();
            }

            Vector3 missing = solver.IKPosition - wrist.position;
            if (firstPerson && missing.magnitude > MinLean)
            {
                hand.Lean(Vector3.ClampMagnitude(missing, MaxLean));
            }

            SetWeights(solver, firstPerson ? Vector3.zero : weights);
            hand.Close(fingers, palm, thumb);

            // Through the wrist bone, as a squashed hand reaches less far than the grip offset.
            paddle.Transform.position = wrist.TransformPoint(Quaternion.Inverse(wrist.rotation) * grip);
        }

        private static void SetWeights(IKSolverLimb solver, Vector3 weights)
        {
            solver.IKPositionWeight = weights.x;
            solver.IKRotationWeight = weights.y;
            solver.maintainRotationWeight = weights.z;
        }

        private static void Bob(Player player)
        {
            Vector3 velocity = player.Velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            _bobAmount = Mathf.MoveTowards(_bobAmount, Mathf.Clamp(speed / 4f, 0f, 1.6f), 3f * Time.deltaTime);
            _bobPhase = (_bobPhase + Mathf.PI * Mathf.Clamp(speed / 0.75f, 0f, 3.5f) * Time.deltaTime) % (2f * Mathf.PI);
        }

        private static void Guard(Action pose)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                pose();
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Log.LogError($"Posing the paddles failed and is now off: {ex}");
            }
        }

        private static Hand GetHand(Transform palm, Transform shoulder, bool left)
        {
            if (palm == null)
            {
                return null;
            }

            if (!Hands.TryGetValue(palm, out Hand hand))
            {
                Hands[palm] = hand = Hand.Create(palm, shoulder, left);
            }

            return hand;
        }

        /// <summary>A hand's finger bones ("Base HumanRDigit21": finger 2, joint 1) and the way they point.</summary>
        private sealed class Hand
        {
            /// <summary>In the palm bone's space: z along the fingers, y out of the palm.</summary>
            public Quaternion Basis;

            private readonly Transform[][] _digits = new Transform[5][];
            private Transform _shoulder;
            private Vector3 _shoulderRest;
            private bool _isLeaning;

            public static Hand Create(Transform palm, Transform shoulder, bool left)
            {
                var hand = new Hand { _shoulder = shoulder };
                for (int digit = 0; digit < 5; digit++)
                {
                    hand._digits[digit] = Chain(palm, (char)('1' + digit));
                }

                if (Array.Exists(hand._digits, digit => digit[0] == null))
                {
                    Plugin.Log.LogWarning($"Missing finger bones under {palm.name}");
                    return null;
                }

                Vector3 fingers = Vector3.zero;
                for (int digit = 1; digit < 5; digit++)
                {
                    fingers += hand._digits[digit][0].localPosition.normalized;
                }

                Vector3 across = hand._digits[1][0].localPosition - hand._digits[4][0].localPosition;
                Vector3 normal = Vector3.Cross(fingers, across) * (left ? -1f : 1f);
                hand.Basis = Quaternion.LookRotation(fingers, normal);
                return hand;
            }

            public void Lean(Vector3 by)
            {
                _shoulderRest = _shoulder.localPosition;
                _shoulder.position += by;
                _isLeaning = true;
            }

            public void ResetShoulder()
            {
                if (_isLeaning && _shoulder != null)
                {
                    _shoulder.localPosition = _shoulderRest;
                }

                _isLeaning = false;
            }

            private static Transform[] Chain(Transform bone, char digit)
            {
                var chain = new Transform[3];
                for (int joint = 0; joint < 3 && bone != null; joint++)
                {
                    bone = chain[joint] = Child(bone, digit);
                }

                return chain;
            }

            private static Transform Child(Transform parent, char digit)
            {
                for (int i = 0; i < parent.childCount; i++)
                {
                    Transform child = parent.GetChild(i);
                    int at = child.name.IndexOf("Digit", StringComparison.Ordinal);
                    if (at >= 0 && at + 5 < child.name.Length && child.name[at + 5] == digit)
                    {
                        return child;
                    }
                }

                return null;
            }

            /// <summary>Which way a bone points without the FOV squash, which rotations do not include.</summary>
            private static Vector3 Direction(Transform bone, Transform next) => bone.rotation * bone.InverseTransformPoint(next.position);

            public void Close(Vector3 fingers, Vector3 palm, Vector3 thumb)
            {
                for (int digit = 1; digit < 5; digit++)
                {
                    Vector3 last = Vector3.zero;
                    for (int joint = 0; joint < 3; joint++)
                    {
                        Transform bone = _digits[digit][joint];
                        if (bone == null)
                        {
                            break;
                        }

                        // The last joint has no next bone; it carries on the way the bone before it pointed.
                        Transform next = joint < 2 ? _digits[digit][joint + 1] : null;
                        Vector3 current = next != null ? Direction(bone, next) : last;
                        float angle = FingerCurl[joint] * Mathf.Deg2Rad;
                        Vector3 wanted = fingers * Mathf.Cos(angle) + palm * Mathf.Sin(angle);
                        bone.rotation = Quaternion.FromToRotation(current, wanted) * bone.rotation;
                        last = wanted;
                    }
                }

                // The thumb rests along the grip, by the button.
                Transform root = _digits[0][0], tip = _digits[0][2] ?? _digits[0][1];
                if (tip != null)
                {
                    Quaternion swing = Quaternion.FromToRotation(Direction(root, tip), thumb + fingers * 0.35f);
                    root.rotation = Quaternion.RotateTowards(Quaternion.identity, swing, ThumbSwing) * root.rotation;
                }
            }
        }
    }
}
