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

        [SerializeField]
        private FixedVector3 gravity = new FixedVector3(Fix64.Zero, (Fix64)(-9.81m), Fix64.Zero);

        [SerializeField, Range(10, 240)]
        private int ticksPerSecond = 50;

        private Context<Entity> _context;
        private FixedForceSystem _forceSystem;
        private FixedMovementSystem _movementSystem;
        private Fix64 _accumulator;
        private readonly List<Entity> _visualEntities = new List<Entity>();
        private readonly List<Transform> _visualTransforms = new List<Transform>();

        public int BodyCount => _visualEntities.Count;

        private void Start()
        {
            _context = new Context<Entity>(5, () => new Entity());
            var forceGroup = _context.GetGroup(Matcher<Entity>.AllOf(ForceIndex, VelocityIndex));
            var movingGroup = _context.GetGroup(Matcher<Entity>.AllOf(ShapeIndex, PositionIndex, VelocityIndex));
            var environmentGroup = _context.GetGroup(Matcher<Entity>.AllOf(ShapeIndex, EnvironmentIndex));

            _forceSystem = new FixedForceSystem(forceGroup, ForceIndex, VelocityIndex);
            _movementSystem = new FixedMovementSystem(
                movingGroup,
                environmentGroup,
                ShapeIndex,
                PositionIndex,
                VelocityIndex);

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

            var step = Fix64.One / (Fix64)ticksPerSecond;
            var frameTime = (Fix64)(decimal)Mathf.Min(Time.deltaTime, 0.25f);
            _accumulator += frameTime;
            var steps = 0;

            while (_accumulator >= step && steps < 15)
            {
                _forceSystem.Gravity = gravity;
                _forceSystem.DeltaTime = step;
                _movementSystem.DeltaTime = step;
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
