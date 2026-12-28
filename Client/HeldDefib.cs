using EFT;
using UnityEngine;

namespace Defibrillator.Client
{
    internal enum DefibPhase
    {
        Ready,
        Charging,
        Charged,
        Zapping
    }

    /// <summary>One defibrillator in a player's hands: what it is doing and how its paddles are held.</summary>
    internal sealed class HeldDefib
    {
        // How long the paddles take to meet before they rub.
        private const float MeetTime = 0.15f;

        private const float ZapTime = 0.55f;

        // The zap pulls back a little, reaches out and stays there. It arrives with the loudest part of the sound.
        private const float PullBackTime = 0.05f;
        private const float ReachTime = 0.15f;
        private const float ReachEnd = 0.32f;

        // Outwards too, or the paddles would cut through each other as they turn.
        private static readonly Vector3 PullBack = new(0.016f, 0f, -0.05f);

        private const float DeploySpeed = 9f;

        // The beeps and rising tone lead up to a full charge, and the hum takes over right on it.
        private const float ChargedLead = DefibSounds.ChargedStartLength - DefibSounds.ChargedFade;

        // The game removes the paddles this long after the put-away starts.
        private const float PutAwayTime = 0.29f;

        public readonly Player Player;
        public readonly Player.UsableItemController Controller;
        public readonly Paddle Left;
        public readonly Paddle Right;

        public DefibPhase Phase { get; private set; }

        /// <summary>Whether the paddles have arrived in the last zap.</summary>
        public bool HasReached { get; private set; }

        private float _phaseTime;
        private float _chargeSeconds;
        private float _rub;
        private float _rubTime;
        private BetterSource _rubLoop;
        private BetterSource _hum;
        private bool _hasPlayedChargedStart;
        private BetterSource _chargedStart;
        private double _chargedStartEnd;
        private PaddlePose _pose = PaddlePose.Lowered;
        private PaddlePose _from;
        private PaddlePose _putAwayFrom;
        private float _putAwayTime;

        public HeldDefib(Player player, Player.UsableItemController controller)
        {
            Player = player;
            Controller = controller;
            foreach (MeshFilter filter in controller.ControllerGameObject.GetComponentsInChildren<MeshFilter>(true))
            {
                switch (filter.sharedMesh?.name)
                {
                    case "defib_paddle_left":
                        Left = new Paddle(filter.transform, true);
                        break;
                    case "defib_paddle_right":
                        Right = new Paddle(filter.transform, false);
                        break;
                }
            }
        }

        public bool IsValid => Left != null && Right != null;

        public Vector3 Position => (Left.Transform.position + Right.Transform.position) / 2f;

        public bool CanUse => !Controller.IsInventoryOpen() &&
                              Controller.CurrentHandsOperation.As<Player.UsableItemController.Idling>() != null;

        private bool IsPutAway => Controller.CurrentHandsOperation.As<Player.UsableItemController.Remove>() != null;

        public void StartCharge(float seconds)
        {
            _chargeSeconds = seconds;
            _hasPlayedChargedStart = false;
            _from = _pose;
            SetPhase(DefibPhase.Charging);
        }

        public void Cancel()
        {
            SetPhase(DefibPhase.Ready);
        }

        public void Zap()
        {
            DefibSounds.Play(DefibSound.Fire, this);
            _from = _pose;
            HasReached = false;
            SetPhase(DefibPhase.Zapping);
        }

        public void Release()
        {
            SetPhase(DefibPhase.Ready);
            Left?.Reset();
            Right?.Reset();
            PaddleHands.Release(this);
        }

        public void Update(float dt)
        {
            float lastPhaseTime = _phaseTime;
            _phaseTime += dt;
            switch (Phase)
            {
                case DefibPhase.Charging when _phaseTime >= _chargeSeconds:
                    // Not through SetPhase, as the rubbing goes on.
                    Phase = DefibPhase.Charged;
                    StopChargedStart();
                    _hum = DefibSounds.Play(DefibSound.ChargedLoop, this);
                    break;
                case DefibPhase.Charging:
                    if (!_hasPlayedChargedStart && _phaseTime >= _chargeSeconds - ChargedLead)
                    {
                        _hasPlayedChargedStart = true;
                        _chargedStart = DefibSounds.Play(DefibSound.Charged, this);
                        _chargedStartEnd = AudioSettings.dspTime + DefibSounds.ChargedStartLength;
                    }

                    break;
                case DefibPhase.Zapping when !HasReached && _phaseTime >= ReachTime:
                    HasReached = true;
                    Flash();
                    break;
                case DefibPhase.Zapping when _phaseTime >= ZapTime:
                    SetPhase(DefibPhase.Ready);
                    break;
            }

            bool isRubbing = Phase is DefibPhase.Charging or DefibPhase.Charged;
            if (isRubbing)
            {
                _rubTime = Mathf.Max(0f, _phaseTime - MeetTime);
                if (lastPhaseTime < MeetTime && _phaseTime >= MeetTime)
                {
                    DefibSounds.Play(DefibSound.Rub, this);
                    _rubLoop = DefibSounds.Play(DefibSound.RubLoop, this);
                }
            }

            if (IsChargedStartPlaying)
            {
                _chargedStart.Position = Position;
            }

            if (_rubLoop != null)
            {
                _rubLoop.Position = Position;
            }

            if (_hum != null)
            {
                _hum.Position = Position;
            }

            _rub = isRubbing ? Mathf.SmoothStep(0f, 1f, _phaseTime / MeetTime) : Mathf.MoveTowards(_rub, 0f, 6f * dt);
            if (IsPutAway)
            {
                PutAway(dt);
                return;
            }

            if (isRubbing)
            {
                _pose = PaddlePose.Lerp(_from, PaddlePose.Rub, _rub);
                return;
            }

            if (Phase == DefibPhase.Zapping && _phaseTime < ReachEnd)
            {
                _pose = PaddlePose.Lerp(_from, PaddlePose.Zap,
                    Mathf.SmoothStep(0f, 1f, (_phaseTime - PullBackTime) / (ReachTime - PullBackTime)));
                _pose.Position += PullBack * Mathf.Sin(Mathf.Clamp01(_phaseTime / ReachTime) * Mathf.PI);
                return;
            }

            _pose = PaddlePose.Lerp(_pose, PaddlePose.Ready, 1f - Mathf.Exp(-DeploySpeed * dt));
        }

        /// <summary>The deploy in reverse. Dropping away at full speed left a ghost of the hands behind with FSR.</summary>
        private void PutAway(float dt)
        {
            if (_putAwayTime == 0f)
            {
                _putAwayFrom = _pose;
            }

            _putAwayTime = Mathf.Min(_putAwayTime + dt, PutAwayTime);
            float done = (Mathf.Exp(DeploySpeed * _putAwayTime) - 1f) / (Mathf.Exp(DeploySpeed * PutAwayTime) - 1f);
            _pose = PaddlePose.Lerp(_putAwayFrom, PaddlePose.Lowered, done);
        }

        /// <summary>Where a paddle is held, relative to the view (or the chest, in third person).</summary>
        public PaddlePose GetPose(Paddle paddle)
        {
            PaddlePose pose = _pose;
            float stroke = _rubTime / DefibSounds.RubLoopLength * 3f * Mathf.PI; // in time with the three strokes of the sound
            if (_rub > 0f)
            {
                Rub(ref pose, stroke, paddle.IsLeft ? -0.85f : 1.15f);
            }

            if (Phase == DefibPhase.Charged)
            {
                float time = Time.time * 45f + (paddle.IsLeft ? 10f : 0f);
                pose.Position += new Vector3(Mathf.PerlinNoise(time, 0f) - 0.5f, Mathf.PerlinNoise(0f, time) - 0.5f, 0f) * 0.003f;
            }

            pose = paddle.IsLeft ? pose.Mirrored() : pose;
            if (_rub > 0f)
            {
                Sway(ref pose, stroke);
            }

            return pose;
        }

        /// <summary>The paddles circle against each other, a little differently each round, while the wrists turn along.</summary>
        private void Rub(ref PaddlePose pose, float stroke, float side)
        {
            float length = Mathf.Lerp(0.022f, 0.034f, Mathf.PerlinNoise(_rubTime * 1.7f, 0.3f));
            float width = Mathf.Lerp(0.006f, 0.022f, Mathf.PerlinNoise(0.7f, _rubTime * 1.7f));
            Vector3 across = Vector3.Cross(pose.Palm, pose.Fingers);
            pose.Position += (pose.Fingers * (Mathf.Cos(stroke) * length) + across * (Mathf.Sin(stroke) * width)) * (side * _rub);
            pose.Fingers = Quaternion.AngleAxis(Mathf.Sin(stroke - 0.5f) * 9f * side * _rub, pose.Palm) * pose.Fingers;
        }

        /// <summary>
        /// Swings and rocks both hands as one, so the paddles stay together. The circles are hardly visible without it, as
        /// the paddles are seen edge-on. The angles keep them from leaning to the right on screen.
        /// </summary>
        private void Sway(ref PaddlePose pose, float stroke)
        {
            Vector3 centre = new(0f, _pose.Position.y, _pose.Position.z);
            Vector3 angles = new(Mathf.Sin(stroke + 1f) * 4f, Mathf.Sin(stroke) * 2f, Mathf.Sin(stroke + 0.4f) * 1.5f + 2f);
            Vector3 shift = new(Mathf.Sin(stroke) * 0.013f + Mathf.Sin(stroke * 0.37f) * 0.005f, Mathf.Cos(stroke * 2f) * 0.004f,
                Mathf.Sin(stroke) * 0.005f);
            Quaternion tilt = Quaternion.Euler(angles * _rub);
            pose.Position = centre + tilt * (pose.Position - centre) + shift * _rub;
            pose.Fingers = tilt * pose.Fingers;
            pose.Palm = tilt * pose.Palm;
        }

        private void SetPhase(DefibPhase phase)
        {
            Phase = phase;
            _phaseTime = 0f;
            StopSounds();
        }

        // Sources are pooled: once a sound has ended, or the game took a loop back, they may be playing something else.
        private bool IsChargedStartPlaying => _chargedStart != null && AudioSettings.dspTime < _chargedStartEnd - 0.1;

        private void StopSounds()
        {
            StopChargedStart();
            StopLoop(ref _rubLoop);
            StopLoop(ref _hum);
        }

        private void StopChargedStart()
        {
            if (IsChargedStartPlaying)
            {
                DefibSounds.Stop(_chargedStart);
            }

            _chargedStart = null;
        }

        private static void StopLoop(ref BetterSource loop)
        {
            if (loop != null && loop.Loop)
            {
                DefibSounds.Stop(loop);
            }

            loop = null;
        }

        private void Flash()
        {
            var flash = new GameObject("DefibrillatorFlash");
            flash.transform.position = Position;
            var light = flash.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.65f, 0.8f, 1f);
            light.intensity = 2.5f;
            light.range = 4f;
            Object.Destroy(flash, 0.09f);
        }
    }

    internal sealed class Paddle
    {
        public readonly Transform Transform;
        public readonly bool IsLeft;

        /// <summary>Where the pose put it, before it was moved into the hand.</summary>
        public Vector3 PosedLocalPosition;

        private readonly Vector3 _restPosition;
        private readonly Quaternion _restRotation;

        public Paddle(Transform transform, bool isLeft)
        {
            Transform = transform;
            IsLeft = isLeft;
            _restPosition = transform.localPosition;
            _restRotation = transform.localRotation;
        }

        /// <summary>Back to the prefab's pose: the game reuses the model, for example for the dropped item.</summary>
        public void Reset()
        {
            if (Transform != null)
            {
                Transform.localPosition = _restPosition;
                Transform.localRotation = _restRotation;
            }
        }
    }
}
