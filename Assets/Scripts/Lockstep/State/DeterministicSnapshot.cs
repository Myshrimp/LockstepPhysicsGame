using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Entitas;

namespace ECSLock.Lockstep
{
    internal sealed class DeterministicSnapshot
    {
        public long Frame { get; }
        public int NextCreationIndex { get; }
        public EntitySnapshot[] Entities { get; }

        public DeterministicSnapshot(long frame, int nextCreationIndex, EntitySnapshot[] entities)
        {
            Frame = frame;
            NextCreationIndex = nextCreationIndex;
            Entities = entities;
        }
    }

    internal sealed class EntitySnapshot
    {
        public int CreationIndex { get; }
        public ComponentSnapshot[] Components { get; }

        public EntitySnapshot(int creationIndex, ComponentSnapshot[] components)
        {
            CreationIndex = creationIndex;
            Components = components;
        }
    }

    internal sealed class ComponentSnapshot
    {
        public int ComponentIndex { get; }
        public Type ComponentType { get; }
        public byte[] Payload { get; }

        public ComponentSnapshot(int componentIndex, Type componentType, byte[] payload)
        {
            ComponentIndex = componentIndex;
            ComponentType = componentType;
            Payload = payload;
        }
    }

    internal sealed class EntitasSnapshotSerializer
    {
        private readonly FieldInfo _creationIndexField;
        private readonly Context<Entity> _world;

        public EntitasSnapshotSerializer(Context<Entity> world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _creationIndexField = typeof(Context<Entity>).GetField(
                "_creationIndex",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (_creationIndexField == null)
            {
                throw new InvalidOperationException(
                    "The installed Entitas version does not expose its creation index field. Update the Entitas snapshot adapter.");
            }
        }

        public DeterministicSnapshot Capture(long frame)
        {
            var entities = _world.GetEntities();
            Array.Sort(entities, (a, b) => a.creationIndex.CompareTo(b.creationIndex));
            var snapshots = new EntitySnapshot[entities.Length];
            for (var i = 0; i < entities.Length; i++)
            {
                snapshots[i] = CaptureEntity(entities[i]);
            }

            return new DeterministicSnapshot(frame, GetNextCreationIndex(), snapshots);
        }

        public void Restore(DeterministicSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var currentEntities = _world.GetEntities();
            Array.Sort(currentEntities, (a, b) => b.creationIndex.CompareTo(a.creationIndex));
            var expectedIds = new HashSet<int>();
            for (var i = 0; i < snapshot.Entities.Length; i++)
            {
                expectedIds.Add(snapshot.Entities[i].CreationIndex);
            }

            for (var i = 0; i < currentEntities.Length; i++)
            {
                if (!expectedIds.Contains(currentEntities[i].creationIndex))
                {
                    currentEntities[i].Destroy();
                }
            }

            var entityMap = new Dictionary<int, Entity>();
            for (var i = 0; i < snapshot.Entities.Length; i++)
            {
                var id = snapshot.Entities[i].CreationIndex;
                var entity = _world.FindEntity(id);
                if (entity == null)
                {
                    SetNextCreationIndex(id);
                    entity = _world.CreateEntity();
                    if (entity.creationIndex != id)
                    {
                        throw new InvalidOperationException("Entitas did not restore the requested entity creation index.");
                    }
                }

                entityMap.Add(id, entity);
            }

            SetNextCreationIndex(snapshot.NextCreationIndex);

            for (var i = 0; i < snapshot.Entities.Length; i++)
            {
                RestoreEntity(snapshot.Entities[i], entityMap);
            }
        }

        private static EntitySnapshot CaptureEntity(Entity entity)
        {
            var indices = entity.GetComponentIndices();
            var components = new List<ComponentSnapshot>(indices.Length);
            for (var i = 0; i < indices.Length; i++)
            {
                var component = entity.GetComponent(indices[i]);
                if (!component.GetType().IsDefined(typeof(DeterministicStateAttribute), false))
                {
                    continue;
                }

                components.Add(new ComponentSnapshot(
                    indices[i],
                    component.GetType(),
                    DeterministicBinarySerializer.Serialize(component, true)));
            }

            return new EntitySnapshot(entity.creationIndex, components.ToArray());
        }

        private static void RestoreEntity(
            EntitySnapshot snapshot,
            IReadOnlyDictionary<int, Entity> entityMap)
        {
            var entity = entityMap[snapshot.CreationIndex];
            var expectedIndices = new HashSet<int>();
            for (var i = 0; i < snapshot.Components.Length; i++)
            {
                expectedIndices.Add(snapshot.Components[i].ComponentIndex);
            }

            var currentIndices = entity.GetComponentIndices();
            for (var i = 0; i < currentIndices.Length; i++)
            {
                var component = entity.GetComponent(currentIndices[i]);
                if (component.GetType().IsDefined(typeof(DeterministicStateAttribute), false)
                    && !expectedIndices.Contains(currentIndices[i]))
                {
                    entity.RemoveComponent(currentIndices[i]);
                }
            }

            for (var i = 0; i < snapshot.Components.Length; i++)
            {
                var componentSnapshot = snapshot.Components[i];
                var component = (IComponent)DeterministicBinarySerializer.Deserialize(
                    componentSnapshot.Payload,
                    componentSnapshot.ComponentType,
                    id => entityMap.TryGetValue(id, out var referenced) ? referenced : null,
                    true);
                entity.ReplaceComponent(componentSnapshot.ComponentIndex, component);
            }
        }

        private int GetNextCreationIndex()
        {
            return (int)_creationIndexField.GetValue(_world);
        }

        private void SetNextCreationIndex(int value)
        {
            _creationIndexField.SetValue(_world, value);
        }
    }

    internal static class DeterministicSnapshotHash
    {
        // FNV-1a is a compact diagnostic hash, not a cryptographic integrity check.
        private const ulong FnvOffsetBasis = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        public static ulong Compute(DeterministicSnapshot snapshot)
        {
            var hash = FnvOffsetBasis;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(snapshot.Frame);
                    writer.Write(snapshot.NextCreationIndex);
                    writer.Write(snapshot.Entities.Length);
                    for (var i = 0; i < snapshot.Entities.Length; i++)
                    {
                        var entity = snapshot.Entities[i];
                        writer.Write(entity.CreationIndex);
                        writer.Write(entity.Components.Length);
                        for (var j = 0; j < entity.Components.Length; j++)
                        {
                            var component = entity.Components[j];
                            writer.Write(component.ComponentIndex);
                            writer.Write(component.ComponentType.FullName);
                            writer.Write(component.Payload.Length);
                            writer.Write(component.Payload);
                        }
                    }

                    writer.Flush();
                    var bytes = stream.GetBuffer();
                    for (var i = 0; i < stream.Length; i++)
                    {
                        hash ^= bytes[i];
                        hash *= FnvPrime;
                    }
                }
            }

            return hash;
        }
    }
}
