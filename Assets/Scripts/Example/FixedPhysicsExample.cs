using System;
using System.Collections.Generic;
using ECSLock.Example.Lockstep;
using ECSLock.Integration;
using ECSLock.Lockstep;
using ECSLock.Physics;
using Entitas;
using FixMath.NET;
using UnityEngine;

namespace ECSLock.Example
{
    /// <summary>
    /// Runs the sample without Unity Rigidbody physics. Unity input becomes
    /// delayed deterministic commands; rendering only reads simulation results.
    /// </summary>
    public sealed class FixedPhysicsExample : MonoBehaviour
    {
        private const int ShapeIndex = 0;
        private const int PositionIndex = 1;
        private const int VelocityIndex = 2;
        private const int ForceIndex = 3;
        private const int EnvironmentIndex = 4;
        private const int MotorIndex = 5;
        private const int RopeIndex = 6;

        [SerializeField]
        private FixedVector3 gravity = new FixedVector3(Fix64.Zero, (Fix64)(-9.81m), Fix64.Zero);

        [SerializeField]
        private TextAsset lockstepConfiguration = null;

        [SerializeField, Min(0)]
        private int localPlayerId = 0;

        private Context<Entity> _context;
        private MotorSystem _motorSystem;
        private RopeSystem _ropeSystem;
        private FixedForceSystem _forceSystem;
        private FixedMovementSystem _movementSystem;
        private LockstepConfiguration _configuration;
        private LockstepEngine _engine;
        private FixedStepAccumulator _clock;
        private DelayedLocalCommandDispatcher _commandDispatcher;
        private readonly List<Entity> _visualEntities = new List<Entity>();
        private readonly List<Transform> _visualTransforms = new List<Transform>();
        private Entity _playerEntity;
        private FixedVector3 _moveIntent;
        private FixedVector3 _lastSubmittedMove;
        private bool _hasSubmittedMove;
        private bool _pendingJump;
        private bool _pendingRopeToggle;
        private LineRenderer _ropeLine;
        private Material _ropeMaterial;

        public int BodyCount => _visualEntities.Count;

        private void Start()
        {
            _context = new Context<Entity>(7, () => new Entity());
            var motorGroup = _context.GetGroup(Matcher<Entity>.AllOf(
                MotorIndex,
                ShapeIndex,
                ForceIndex,
                VelocityIndex));
            var ropeGroup = _context.GetGroup(Matcher<Entity>.AllOf(
                RopeIndex,
                ShapeIndex,
                PositionIndex,
                VelocityIndex,
                ForceIndex));
            var targetGroup = _context.GetGroup(Matcher<Entity>.AllOf(ShapeIndex));
            var forceGroup = _context.GetGroup(Matcher<Entity>.AllOf(ForceIndex, VelocityIndex));
            var movingGroup = _context.GetGroup(Matcher<Entity>.AllOf(ShapeIndex, PositionIndex, VelocityIndex));
            var environmentGroup = _context.GetGroup(Matcher<Entity>.AllOf(ShapeIndex, EnvironmentIndex));

            _motorSystem = new MotorSystem(motorGroup, MotorIndex, ForceIndex, VelocityIndex);
            _ropeSystem = new RopeSystem(
                ropeGroup,
                targetGroup,
                RopeIndex,
                ShapeIndex,
                PositionIndex,
                VelocityIndex,
                ForceIndex,
                MotorIndex);
            _forceSystem = new FixedForceSystem(forceGroup, ForceIndex, VelocityIndex);
            _movementSystem = new FixedMovementSystem(
                movingGroup,
                environmentGroup,
                ShapeIndex,
                PositionIndex,
                VelocityIndex,
                MotorIndex);

            CreateRopeLine();
            var colorIndex = 0;
            foreach (var authoring in FindObjectsOfType<ShapeAuthoring>())
            {
                var shape = authoring.CreateComponent();
                if (shape.Shapes.Count == 0)
                {
                    Debug.LogWarning(authoring.name + " has no baked shapes and was not added to the sample.", authoring);
                    continue;
                }

                var entity = _context.CreateEntity();
                authoring.AddToEntity(entity, ShapeIndex, EnvironmentIndex);
                entity.AddComponent(PositionIndex, new PositionComponent
                {
                    Value = ToFixed(authoring.transform.position)
                });
                entity.AddComponent(VelocityIndex, new VelocityComponent());
                entity.AddComponent(ForceIndex, new ForceComponent());

                var motorAuthoring = authoring.GetComponent<MotorAuthoring>();
                if (motorAuthoring != null && !authoring.IsEnvironment)
                {
                    entity.AddComponent(MotorIndex, motorAuthoring.CreateMotor());
                    entity.AddComponent(RopeIndex, motorAuthoring.CreateRope());
                    if (_playerEntity == null)
                    {
                        _playerEntity = entity;
                    }
                }

                _visualEntities.Add(entity);
                _visualTransforms.Add(authoring.transform);

                if (!authoring.IsEnvironment)
                {
                    SetBodyColor(authoring, colorIndex++);
                }
            }

            InitializeLockstep();
        }

        private void InitializeLockstep()
        {
            var configurationAsset = lockstepConfiguration != null
                ? lockstepConfiguration
                : Resources.Load<TextAsset>("Lockstep/LockstepConfig");
            if (configurationAsset == null)
            {
                throw new InvalidOperationException(
                    "Missing Resources/Lockstep/LockstepConfig.json. Assign a configuration TextAsset explicitly.");
            }

            _configuration = UnityLockstepConfigurationLoader.Load(configurationAsset);
            var registry = new LockstepCommandRegistry();
            registry.AutoRegisterLoaded(_configuration.CommandAssemblyNames);
            var simulation = new DelegateLockstepSimulation(_context, ExecuteSimulationFrame);

            // The constructor captures frame -1 only after every entity exists.
            _engine = new LockstepEngine(_configuration, simulation, registry);
            _clock = new FixedStepAccumulator(_configuration);
            _commandDispatcher = new DelayedLocalCommandDispatcher(_engine, localPlayerId);
        }

        private void ExecuteSimulationFrame(LockstepFrameContext frame)
        {
            _motorSystem.DeltaTime = frame.DeltaTime;
            _ropeSystem.DeltaTime = frame.DeltaTime;
            _forceSystem.Gravity = gravity;
            _forceSystem.DeltaTime = frame.DeltaTime;
            _movementSystem.DeltaTime = frame.DeltaTime;
            _motorSystem.Execute();
            _ropeSystem.Execute();
            _forceSystem.Execute();
            _movementSystem.Execute();
        }

        private void Update()
        {
            if (_context == null || _engine == null)
            {
                return;
            }

            ReadPlayerInput();
            var frameTime = (Fix64)(decimal)Mathf.Min(Time.deltaTime, 0.25f);
            _clock.Advance(frameTime, _engine, SubmitLocalCommands);

            for (var i = 0; i < _visualEntities.Count; i++)
            {
                var position = (PositionComponent)_visualEntities[i].GetComponent(PositionIndex);
                _visualTransforms[i].position = ToUnity(position.Value);
            }

            UpdateRopeLine();
        }

        private void ReadPlayerInput()
        {
            if (_playerEntity == null)
            {
                return;
            }

            var x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            var z = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            _moveIntent = new FixedVector3((Fix64)x, Fix64.Zero, (Fix64)z);
            _pendingJump |= Input.GetKeyDown(KeyCode.Space);
            _pendingRopeToggle |= Input.GetKeyDown(KeyCode.E);
        }

        private void SubmitLocalCommands()
        {
            if (_playerEntity == null)
            {
                return;
            }

            var entityId = _playerEntity.creationIndex;
            if (!_hasSubmittedMove || _moveIntent != _lastSubmittedMove)
            {
                _commandDispatcher.Submit(new SetMotorMoveCommand
                {
                    EntityId = entityId,
                    XRaw = _moveIntent.XRaw,
                    YRaw = _moveIntent.YRaw,
                    ZRaw = _moveIntent.ZRaw
                });
                _lastSubmittedMove = _moveIntent;
                _hasSubmittedMove = true;
            }

            if (_pendingJump)
            {
                _commandDispatcher.Submit(new RequestJumpCommand { EntityId = entityId });
                _pendingJump = false;
            }

            if (_pendingRopeToggle)
            {
                _commandDispatcher.Submit(new ToggleRopeCommand { EntityId = entityId });
                _pendingRopeToggle = false;
            }
        }

        private void CreateRopeLine()
        {
            _ropeLine = gameObject.AddComponent<LineRenderer>();
            _ropeLine.useWorldSpace = true;
            _ropeLine.positionCount = 2;
            _ropeLine.startWidth = 0.045f;
            _ropeLine.endWidth = 0.025f;
            _ropeLine.numCapVertices = 4;
            _ropeLine.startColor = new Color(0.25f, 0.95f, 1f);
            _ropeLine.endColor = new Color(0.95f, 0.85f, 0.25f);
            var shader = Shader.Find("Sprites/Default");
            _ropeMaterial = new Material(shader);
            _ropeLine.material = _ropeMaterial;
            _ropeLine.enabled = false;
        }

        private void UpdateRopeLine()
        {
            if (_ropeLine == null)
            {
                return;
            }

            var rope = _playerEntity?.GetLockstepComponent<RopeComponent>();
            var position = _playerEntity?.GetLockstepComponent<PositionComponent>();
            var visible = rope != null && position != null && (rope.IsFiring || rope.IsConnected);
            _ropeLine.enabled = visible;
            if (!visible)
            {
                return;
            }

            _ropeLine.SetPosition(0, ToUnity(position.Value));
            _ropeLine.SetPosition(1, ToUnity(rope.Tip));
        }

        private void OnGUI()
        {
            if (_engine == null)
            {
                return;
            }

            GUI.Label(
                new Rect(16f, 14f, 850f, 26f),
                "Move: WASD / Arrows    Jump: Space    Fire or release rope: E");
            var motor = _playerEntity?.GetLockstepComponent<MotorComponent>();
            var rope = _playerEntity?.GetLockstepComponent<RopeComponent>();
            if (motor != null && rope != null)
            {
                var ropeState = rope.IsConnected
                    ? "Connected - damped spring active"
                    : rope.IsFiring ? "Firing" : "Ready";
                GUI.Label(
                    new Rect(16f, 40f, 850f, 26f),
                    "Rope: " + ropeState + "    Grounded: " + motor.IsGrounded);
            }

            GUI.Label(
                new Rect(16f, 66f, 850f, 26f),
                "Frame: " + _engine.CurrentFrame
                + "    Input delay: " + _configuration.InputDelayFrames + " frames"
                + "    Next command target: " + _commandDispatcher.NextTargetFrame);
        }

        private void OnDestroy()
        {
            _engine?.Dispose();
            if (_ropeMaterial != null)
            {
                Destroy(_ropeMaterial);
            }
        }

        private static void SetBodyColor(ShapeAuthoring authoring, int index)
        {
            var renderer = authoring.GetComponent<Renderer>();
            if (renderer == null)
            {
                return;
            }

            var colors = new[]
            {
                new Color(0.95f, 0.30f, 0.25f),
                new Color(0.20f, 0.65f, 0.95f),
                new Color(0.98f, 0.75f, 0.20f),
                new Color(0.45f, 0.85f, 0.40f),
                new Color(0.75f, 0.45f, 0.95f)
            };
            renderer.material.color = colors[index % colors.Length];
        }

        private static FixedVector3 ToFixed(Vector3 value)
        {
            return new FixedVector3(
                (Fix64)(decimal)value.x,
                (Fix64)(decimal)value.y,
                (Fix64)(decimal)value.z);
        }

        private static Vector3 ToUnity(FixedVector3 value)
        {
            // Float is used only for presentation, never for simulation.
            return new Vector3((float)value.X, (float)value.Y, (float)value.Z);
        }
    }
}
