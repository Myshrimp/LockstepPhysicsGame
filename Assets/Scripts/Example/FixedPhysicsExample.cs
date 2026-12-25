using System;
using System.Collections.Generic;
using ECSLock.Physics;
using Entitas;
using FixMath.NET;
using UnityEngine;

namespace ECSLock.Example
{
    /// <summary>
    /// Runs the sample without Unity Rigidbody physics. ShapeAuthoring remains
    /// untouched; every entity receives a runtime deep copy of its shapes.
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

        [SerializeField, Range(10, 240)]
        private int ticksPerSecond = 50;

        private Context<Entity> _context;
        private MotorSystem _motorSystem;
        private RopeSystem _ropeSystem;
        private FixedForceSystem _forceSystem;
        private FixedMovementSystem _movementSystem;
        private Fix64 _accumulator;
        private readonly List<Entity> _visualEntities = new List<Entity>();
        private readonly List<Transform> _visualTransforms = new List<Transform>();
        private MotorComponent _playerMotor;
        private RopeComponent _playerRope;
        private PositionComponent _playerPosition;
        private LineRenderer _ropeLine;
        private Material _ropeMaterial;
        private bool _pendingJump;
        private bool _pendingRopeToggle;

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
                    var motor = motorAuthoring.CreateMotor();
                    var rope = motorAuthoring.CreateRope();
                    entity.AddComponent(MotorIndex, motor);
                    entity.AddComponent(RopeIndex, rope);
                    if (_playerMotor == null)
                    {
                        _playerMotor = motor;
                        _playerRope = rope;
                        _playerPosition = (PositionComponent)entity.GetComponent(PositionIndex);
                    }
                }

                _visualEntities.Add(entity);
                _visualTransforms.Add(authoring.transform);

                if (!authoring.IsEnvironment)
                {
                    SetBodyColor(authoring, colorIndex++);
                }
            }
        }

        private void Update()
        {
            if (_context == null || ticksPerSecond <= 0)
            {
                return;
            }

            ReadPlayerInput();
            var step = Fix64.One / (Fix64)ticksPerSecond;
            var frameTime = (Fix64)(decimal)Mathf.Min(Time.deltaTime, 0.25f);
            _accumulator += frameTime;
            var steps = 0;

            while (_accumulator >= step && steps < 15)
            {
                if (_playerMotor != null)
                {
                    // Queue edge inputs until a fixed tick actually consumes them.
                    _playerMotor.JumpRequested |= _pendingJump;
                    _playerRope.FireRequested |= _pendingRopeToggle;
                    _pendingJump = false;
                    _pendingRopeToggle = false;
                }

                _motorSystem.DeltaTime = step;
                _ropeSystem.DeltaTime = step;
                _forceSystem.Gravity = gravity;
                _forceSystem.DeltaTime = step;
                _movementSystem.DeltaTime = step;
                _motorSystem.Execute();
                _ropeSystem.Execute();
                _forceSystem.Execute();
                _movementSystem.Execute();
                _accumulator -= step;
                steps++;
            }

            if (steps == 15)
            {
                _accumulator = Fix64.Zero;
            }

            for (var i = 0; i < _visualEntities.Count; i++)
            {
                var position = (PositionComponent)_visualEntities[i].GetComponent(PositionIndex);
                _visualTransforms[i].position = ToUnity(position.Value);
            }

            UpdateRopeLine();
        }

        private void ReadPlayerInput()
        {
            if (_playerMotor == null)
            {
                return;
            }

            var x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            var z = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            _playerMotor.MoveIntent = new FixedVector3((Fix64)x, Fix64.Zero, (Fix64)z);
            _pendingJump |= Input.GetKeyDown(KeyCode.Space);
            _pendingRopeToggle |= Input.GetKeyDown(KeyCode.E);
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

            var visible = _playerRope != null && (_playerRope.IsFiring || _playerRope.IsConnected);
            _ropeLine.enabled = visible;
            if (!visible)
            {
                return;
            }

            _ropeLine.SetPosition(0, ToUnity(_playerPosition.Value));
            _ropeLine.SetPosition(1, ToUnity(_playerRope.Tip));
        }

        private void OnGUI()
        {
            if (_context == null)
            {
                return;
            }

            GUI.Label(
                new Rect(16f, 14f, 850f, 26f),
                "Move: WASD / Arrows    Jump: Space    Fire or release rope: E");
            if (_playerMotor != null)
            {
                var ropeState = _playerRope.IsConnected
                    ? "Connected - damped spring active"
                    : _playerRope.IsFiring ? "Firing" : "Ready";
                GUI.Label(
                    new Rect(16f, 40f, 850f, 26f),
                    "Rope: " + ropeState + "    Grounded: " + _playerMotor.IsGrounded);
            }
        }

        private void OnDestroy()
        {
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
