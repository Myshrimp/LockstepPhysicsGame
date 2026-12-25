using System;
using Entitas;
using UnityEngine;

namespace ECSLock.Physics
{
    /// <summary>
    /// Scene-side serialized authoring data. AddToEntity creates a deep copy so
    /// runtime systems never mutate the data saved in the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShapeAuthoring : MonoBehaviour
    {
        [SerializeField]
        private ShapeComponent shape = new ShapeComponent();

        [SerializeField]
        private bool isEnvironment;

        public bool IsEnvironment => isEnvironment;

        public ShapeComponent CreateComponent()
        {
            return (shape ?? new ShapeComponent()).DeepCopy();
        }

        public void Configure(ShapeComponent value, bool environment)
        {
            shape = (value ?? new ShapeComponent()).DeepCopy();
            isEnvironment = environment;
        }

        public void AddToEntity(Entity entity, int shapeComponentIndex, int environmentTagComponentIndex)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            var component = CreateComponent();
            if (entity.HasComponent(shapeComponentIndex))
            {
                entity.ReplaceComponent(shapeComponentIndex, component);
            }
            else
            {
                entity.AddComponent(shapeComponentIndex, component);
            }

            if (isEnvironment && !entity.HasComponent(environmentTagComponentIndex))
            {
                entity.AddComponent(environmentTagComponentIndex, new EnvironmentTag());
            }
        }
    }
}
