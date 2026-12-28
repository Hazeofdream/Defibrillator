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
        private const float ZapTime = 0.55f;
        private const float ThrustTime = 0.22f;
        private const float DeploySpeed = 9f;

        // The game removes the paddles this long after the put-away starts.
        private const float PutAwayTime = 0.29f;

        public readonly Player Player;
        public readonly Player.UsableItemController Controller;
        public readonly Paddle Left;
        public readonly Paddle Right;

        public DefibPhase Phase { get; private set; }

        private float _phaseTime;
        private float _chargeSeconds;
        private float _rub;
        private float _rubTime;
        private BetterSource _loop;
        private BetterSource _chargedStart;
        private double _chargedStartEnd;
        private PaddlePose _pose = PaddlePose.Lowered;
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
            SetPhase(DefibPhase.Charging);
            DefibSounds.Play(DefibSound.Rub, this);
            _loop = DefibSounds.Play(DefibSound.RubLoop, this);
        }

        public void Cancel()
        {
            SetPhase(DefibPhase.Ready);
        }

        public void Zap()
        {
            DefibSounds.Play(DefibSound.Fire, this);
            Flash();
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
            _phaseTime += dt;
            switch (Phase)
            {
                case DefibPhase.Charging when _phaseTime >= _chargeSeconds:
                    SetPhase(DefibPhase.Charged);
                    // The hum already runs under the beeps, so there is no switch to hear when they end.
                    _loop = DefibSounds.Play(DefibSound.ChargedLoop, this);
                    _chargedStart = DefibSounds.Play(DefibSound.Charged, this);
                    _chargedStartEnd = AudioSettings.dspTime + DefibSounds.ChargedStartLength;
                    break;
                case DefibPhase.Charging:
                    _rubTime = _phaseTime;
                    break;
                case DefibPhase.Zapping when _phaseTime >= ZapTime:
                    SetPhase(DefibPhase.Ready);
                    break;
            }

            if (IsChargedStartPlaying)
            {
                _chargedStart.Position = Position;
            }

            if (_loop != null)
            {
                _loop.Position = Position;
            }

            _rub = Mathf.MoveTowards(_rub, Phase == DefibPhase.Charging ? 1f : 0f, 6f * dt);
            if (IsPutAway)
            {
                PutAway(dt);
                return;
            }

            var (target, speed) = Phase switch
            {
                DefibPhase.Charging => (PaddlePose.Rub, 14f),
                DefibPhase.Charged => (PaddlePose.Charged, 10f),
                DefibPhase.Zapping when _phaseTime < ThrustTime => (PaddlePose.Zap, 35f),
                _ => (PaddlePose.Ready, DeploySpeed),
            };
            _pose = PaddlePose.Lerp(_pose, target, 1f - Mathf.Exp(-speed * dt));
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
            if (_rub > 0f)
            {
                // The paddles slide against each other in time with the three strokes of the sound.
                float angle = _rubTime / DefibSounds.RubLoopLength * 3f * Mathf.PI;
                float slide = Mathf.Cos(angle) * 0.03f * _rub * (paddle.IsLeft ? -1f : 1f);
                pose.Position += pose.Fingers * slide;
            }

            if (Phase == DefibPhase.Charged)
            {
                float time = Time.time * 45f + (paddle.IsLeft ? 10f : 0f);
                pose.Position += new Vector3(Mathf.PerlinNoise(time, 0f) - 0.5f, Mathf.PerlinNoise(0f, time) - 0.5f, 0f) * 0.003f;
            }

            return paddle.IsLeft ? pose.Mirrored() : pose;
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
            if (IsChargedStartPlaying)
            {
                DefibSounds.Stop(_chargedStart);
            }

            if (_loop != null && _loop.Loop)
            {
                DefibSounds.Stop(_loop);
            }

            _chargedStart = null;
            _loop = null;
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
