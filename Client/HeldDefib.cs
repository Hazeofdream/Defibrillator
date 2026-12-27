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

        public readonly Player Player;
        public readonly Player.UsableItemController Controller;
        public readonly Paddle Left;
        public readonly Paddle Right;

        public DefibPhase Phase { get; private set; }

        private float _phaseTime;
        private float _chargeSeconds;
        private float _nextRub;
        private float _rub;
        private PaddlePose _pose = PaddlePose.Lowered;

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
            _nextRub = 0f;
            SetPhase(DefibPhase.Charging);
        }

        public void Cancel()
        {
            DefibSounds.StopRub(this);
            SetPhase(DefibPhase.Ready);
        }

        public void Zap()
        {
            DefibSounds.StopRub(this);
            DefibSounds.Play(DefibSound.Fire, this);
            Flash();
            SetPhase(DefibPhase.Zapping);
        }

        public void Release()
        {
            DefibSounds.StopRub(this);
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
                    DefibSounds.StopRub(this);
                    DefibSounds.Play(DefibSound.Charged, this);
                    SetPhase(DefibPhase.Charged);
                    break;
                case DefibPhase.Charging when _phaseTime >= _nextRub:
                    DefibSounds.Play(DefibSound.Rub, this);
                    _nextRub += DefibSounds.RubLength;
                    break;
                case DefibPhase.Zapping when _phaseTime >= ZapTime:
                    SetPhase(DefibPhase.Ready);
                    break;
            }

            var (target, speed) = Phase switch
            {
                _ when IsPutAway => (PaddlePose.Lowered, 12f),
                DefibPhase.Charging => (PaddlePose.Rub, 14f),
                DefibPhase.Charged => (PaddlePose.Charged, 10f),
                DefibPhase.Zapping when _phaseTime < ThrustTime => (PaddlePose.Zap, 35f),
                _ => (PaddlePose.Ready, 9f),
            };
            _pose = PaddlePose.Lerp(_pose, target, 1f - Mathf.Exp(-speed * dt));
            _rub = Mathf.MoveTowards(_rub, Phase == DefibPhase.Charging ? 1f : 0f, 6f * dt);
        }

        /// <summary>Where a paddle is held, relative to the view (or the chest, in third person).</summary>
        public PaddlePose GetPose(Paddle paddle)
        {
            PaddlePose pose = _pose;
            if (_rub > 0f)
            {
                // Two strokes per rub sound, the paddles sliding against each other.
                float angle = _phaseTime / DefibSounds.RubLength * 4f * Mathf.PI;
                float slide = Mathf.Sin(angle) * 0.03f * _rub * (paddle.IsLeft ? -1f : 1f);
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
