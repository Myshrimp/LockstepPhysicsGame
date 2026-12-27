using System;
using System.Collections.Generic;
using Entitas;

namespace ECSLock.Lockstep
{
    public static class EntitasLockstepExtensions
    {
        public static Entity FindEntity(this Context<Entity> world, int creationIndex)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var entities = world.GetEntities();
            for (var i = 0; i < entities.Length; i++)
            {
                if (entities[i].creationIndex == creationIndex)
                {
                    return entities[i];
                }
            }

            return null;
        }

        public static T GetLockstepComponent<T>(this Entity entity) where T : class, IComponent
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            var indices = entity.GetComponentIndices();
            for (var i = 0; i < indices.Length; i++)
            {
                if (entity.GetComponent(indices[i]) is T component)
                {
                    return component;
                }
            }

            return null;
        }

        public static IEnumerable<Entity> EntitiesByCreationIndex(this Context<Entity> world)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var entities = world.GetEntities();
            Array.Sort(entities, (a, b) => a.creationIndex.CompareTo(b.creationIndex));
            return entities;
        }
    }
}
