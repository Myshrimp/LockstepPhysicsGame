using System;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Single force entry point. Construct with the project's generated component
    /// indices; no concrete generated GameContext is required.
    /// </summary>
    public sealed class FixedForceSystem : IExecuteSystem
    {
        private readonly IGroup<Entity> _entities;
        private readonly int _forceComponentIndex;
        private readonly int _velocityComponentIndex;

        public FixedVector3 Gravity;
        public Fix64 DeltaTime;

        public FixedForceSystem(
            IGroup<Entity> entities,
            int forceComponentIndex,
            int velocityComponentIndex)
        {
            _entities = entities ?? throw new ArgumentNullException(nameof(entities));
            _forceComponentIndex = forceComponentIndex;
            _velocityComponentIndex = velocityComponentIndex;
        }

        public void Execute()
        {
            if (DeltaTime < Fix64.Zero)
            {
                throw new InvalidOperationException("DeltaTime cannot be negative.");
            }

            foreach (var entity in _entities.GetEntities())
            {
                var force = (ForceComponent)entity.GetComponent(_forceComponentIndex);
                var velocity = (VelocityComponent)entity.GetComponent(_velocityComponentIndex);

                if (ForceUtility.IsEnvironment(entity))
                {
                    force.Clear();
                    continue;
                }

                if (force.Mass <= Fix64.Zero)
                {
                    throw new InvalidOperationException("ForceComponent.Mass must be greater than zero.");
                }

                var impulseVelocity = force.AccumulatedImpulse / force.Mass;
                var acceleration = Gravity + force.AccumulatedForce / force.Mass;
                velocity.Value += impulseVelocity + acceleration * DeltaTime;
                force.Clear();
            }
        }
    }

    public static class ForceUtility
    {
        public static bool IsEnvironment(Entity entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            foreach (var component in entity.GetComponents())
            {
                if (component is EnvironmentTag)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool AddForce(Entity entity, int forceComponentIndex, FixedVector3 force)
        {
            if (IsEnvironment(entity))
            {
                ClearPendingForces(entity, forceComponentIndex);
                return false;
            }

            var component = GetForce(entity, forceComponentIndex);
            component.AccumulatedForce += force;
            return true;
        }

        public static bool AddImpulse(Entity entity, int forceComponentIndex, FixedVector3 impulse)
        {
            if (IsEnvironment(entity))
            {
                ClearPendingForces(entity, forceComponentIndex);
                return false;
            }

            var component = GetForce(entity, forceComponentIndex);
            component.AccumulatedImpulse += impulse;
            return true;
        }

        public static void ClearPendingForces(Entity entity, int forceComponentIndex)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            if (entity.HasComponent(forceComponentIndex))
            {
                GetForce(entity, forceComponentIndex).Clear();
            }
        }

        private static ForceComponent GetForce(Entity entity, int forceComponentIndex)
        {
            if (!entity.HasComponent(forceComponentIndex))
            {
                throw new InvalidOperationException("Entity does not have the specified ForceComponent.");
            }

            return (ForceComponent)entity.GetComponent(forceComponentIndex);
        }
    }
}
