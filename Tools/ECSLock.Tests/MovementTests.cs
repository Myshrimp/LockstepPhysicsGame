using System;
using ECSLock.Physics;
using Entitas;
using FixMath.NET;

internal static class MovementTests
{
    public static void SphereBoxCapsuleLand()
    {
        var context = new Context<Entity>(5, () => new Entity());
        var forceGroup = context.GetGroup(Matcher<Entity>.AllOf(3, 2));
        var movingGroup = context.GetGroup(Matcher<Entity>.AllOf(0, 1, 2));
        var environmentGroup = context.GetGroup(Matcher<Entity>.AllOf(0, 4));
        var force = new FixedForceSystem(forceGroup, 3, 2)
        {
            Gravity = V(0, -9.81m, 0),
            DeltaTime = F(0.02m)
        };
        var movement = new FixedMovementSystem(movingGroup, environmentGroup, 0, 1, 2)
        {
            DeltaTime = F(0.02m)
        };

        var ground = AddBody(context, FixedShape.Box(V(0, -0.5m, 0), V(12, 1, 12)), V(0, -0.5m, 0), true);
        var sphere = AddBody(context, FixedShape.Sphere(V(-3, 5, 0), F(0.6m)), V(-3, 5, 0), false);
        var box = AddBody(context, FixedShape.Box(V(0, 7, 0), V(1.2m, 1.2m, 1.2m)), V(0, 7, 0), false);
        var capsule = AddBody(context, FixedShape.Capsule(V(3, 6, 0), F(0.5m), F(2.5m), FixedVector3.UnitY), V(3, 6, 0), false);

        for (var tick = 0; tick < 250; tick++)
        {
            force.Execute();
            movement.Execute();
        }

        AssertNear(Position(sphere).Value.Y, F(0.6m), "Sphere did not land at ground height.");
        AssertNear(Position(box).Value.Y, F(0.6m), "Box did not land at ground height.");
        AssertNear(Position(capsule).Value.Y, F(1.25m), "Capsule did not land at ground height.");
        Assert(Velocity(sphere).Value == FixedVector3.Zero, "Sphere retained velocity after landing.");
        Assert(Velocity(box).Value == FixedVector3.Zero, "Box retained velocity after landing.");
        Assert(Velocity(capsule).Value == FixedVector3.Zero, "Capsule retained velocity after landing.");
        Assert(Position(ground).Value == V(0, -0.5m, 0), "Environment moved under gravity.");
        Assert(Velocity(ground).Value == FixedVector3.Zero, "Environment received gravity.");
    }

    private static Entity AddBody(
        Context<Entity> context,
        FixedShape shape,
        FixedVector3 position,
        bool environment)
    {
        var entity = context.CreateEntity();
        var shapes = new ShapeComponent();
        shapes.Shapes.Add(shape);
        entity.AddComponent(0, shapes);
        entity.AddComponent(1, new PositionComponent { Value = position });
        entity.AddComponent(2, new VelocityComponent());
        entity.AddComponent(3, new ForceComponent());
        if (environment)
        {
            entity.AddComponent(4, new EnvironmentTag());
        }

        return entity;
    }

    private static PositionComponent Position(Entity entity) => (PositionComponent)entity.GetComponent(1);
    private static VelocityComponent Velocity(Entity entity) => (VelocityComponent)entity.GetComponent(2);
    private static Fix64 F(decimal value) => (Fix64)value;
    private static FixedVector3 V(decimal x, decimal y, decimal z) => new FixedVector3(F(x), F(y), F(z));

    private static void AssertNear(Fix64 actual, Fix64 expected, string message)
    {
        if (Fix64.Abs(actual - expected) > F(0.001m))
        {
            throw new InvalidOperationException(message + $" Expected {expected}, actual {actual}.");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
