using System;
using System.Collections.Generic;
using ECSLock.Physics;
using Entitas;
using FixMath.NET;

internal static class Program
{
    private static readonly List<string> Failures = new List<string>();
    private static int _passed;

    private static int Main()
    {
        Run("Fixed vector raw serialization and math", VectorMath);
        Run("Sphere/sphere overlap, separation, and contact", SphereSphere);
        Run("Box/box overlap, separation, and contact", BoxBox);
        Run("Sphere/box overlap, separation, and contact", SphereBox);
        Run("Sphere/capsule overlap, separation, and arbitrary axis", SphereCapsule);
        Run("Capsule/capsule overlap and parallel separation", CapsuleCapsule);
        Run("Capsule/box intersection, face contact, and separation", CapsuleBox);
        Run("Invalid dimensions normalize safely", Normalization);
        Run("Compound shapes collide and deep-copy correctly", CompoundShapes);
        Run("Dynamic entity receives force, gravity, and impulse", DynamicForces);
        Run("EnvironmentTag rejects every force and preserves velocity", EnvironmentForces);
        Run("Falling sphere, box, and capsule land while ground stays fixed", MovementTests.SphereBoxCapsuleLand);
        Run("Motor applies force, limits horizontal speed, and jumps", MotorRopeTests.MotorForceSpeedAndJump);
        Run("Ground friction stops without reversing", MotorRopeTests.GroundFrictionStopsWithoutReversing);
        Run("Environment motor rejects force and impulse", MotorRopeTests.EnvironmentMotorRejectsForce);
        Run("Fixed rays hit sphere, box, capsule, and nearest entity", MotorRopeTests.RaycastShapesAndNearestEntity);
        Run("Rope advances, attaches, pulls, releases, and spares environment", MotorRopeTests.RopeFliesAndConnectsToEnvironment);
        Run("Rope spring and damping apply opposite forces", MotorRopeTests.RopeSpringAndDampingApplyOppositeForces);
        Run("Grounded motor slides horizontally and jumps", MotorRopeTests.GroundedMotorSlidesAndJumps);

        Console.WriteLine($"Passed: {_passed}; Failed: {Failures.Count}");
        foreach (var failure in Failures)
        {
            Console.Error.WriteLine(failure);
        }

        return Failures.Count == 0 ? 0 : 1;
    }

    private static void VectorMath()
    {
        var value = new FixedVector3(F(1), F(-2), F(3));
        var copy = FixedVector3.FromRaw(value.XRaw, value.YRaw, value.ZRaw);
        Assert(value == copy, "Raw values must round-trip.");
        Assert(FixedVector3.Dot(value, new FixedVector3(F(2), F(2), F(-1))) == F(-5), "Dot product mismatch.");
        Assert(FixedVector3.Cross(FixedVector3.UnitX, FixedVector3.UnitY) == FixedVector3.UnitZ, "Cross product mismatch.");
        Assert(FixedVector3.UnitX.Length == Fix64.One, "Unit vector length mismatch.");
    }

    private static void SphereSphere()
    {
        var a = FixedShape.Sphere(V(0, 0, 0), F(1));
        Assert(ShapeCollision.Overlaps(a, FixedShape.Sphere(V(1.5m, 0, 0), F(1))), "Overlapping spheres missed.");
        Assert(ShapeCollision.Overlaps(a, FixedShape.Sphere(V(2, 0, 0), F(1))), "Touching spheres missed.");
        Assert(!ShapeCollision.Overlaps(a, FixedShape.Sphere(V(2.001m, 0, 0), F(1))), "Separated spheres collided.");
    }

    private static void BoxBox()
    {
        var a = FixedShape.Box(V(0, 0, 0), V(2, 2, 2));
        Assert(ShapeCollision.Overlaps(a, FixedShape.Box(V(1, 1, 1), V(2, 2, 2))), "Overlapping boxes missed.");
        Assert(ShapeCollision.Overlaps(a, FixedShape.Box(V(2, 0, 0), V(2, 2, 2))), "Touching boxes missed.");
        Assert(!ShapeCollision.Overlaps(a, FixedShape.Box(V(2.001m, 0, 0), V(2, 2, 2))), "Separated boxes collided.");
    }

    private static void SphereBox()
    {
        var box = FixedShape.Box(V(0, 0, 0), V(2, 2, 2));
        Assert(ShapeCollision.Overlaps(FixedShape.Sphere(V(1.5m, 0, 0), F(1)), box), "Overlapping sphere/box missed.");
        Assert(ShapeCollision.Overlaps(FixedShape.Sphere(V(2, 0, 0), F(1)), box), "Touching sphere/box missed.");
        Assert(!ShapeCollision.Overlaps(FixedShape.Sphere(V(2.001m, 0, 0), F(1)), box), "Separated sphere/box collided.");
        Assert(ShapeCollision.Overlaps(FixedShape.Sphere(V(1.2m, 1.2m, 0), F(0.5m)), box), "Corner overlap missed.");
    }

    private static void SphereCapsule()
    {
        var capsule = FixedShape.Capsule(V(0, 0, 0), F(0.5m), F(4), FixedVector3.UnitX);
        Assert(ShapeCollision.Overlaps(FixedShape.Sphere(V(1.5m, 0.75m, 0), F(0.25m)), capsule), "Capsule side contact missed.");
        Assert(ShapeCollision.Overlaps(FixedShape.Sphere(V(2.25m, 0, 0), F(0.75m)), capsule), "Capsule cap overlap missed.");
        Assert(!ShapeCollision.Overlaps(FixedShape.Sphere(V(0, 1.001m, 0), F(0.5m)), capsule), "Separated sphere/capsule collided.");
    }

    private static void CapsuleCapsule()
    {
        var a = FixedShape.Capsule(V(0, 0, 0), F(0.5m), F(4), FixedVector3.UnitY);
        var touching = FixedShape.Capsule(V(1, 0, 0), F(0.5m), F(4), FixedVector3.UnitY);
        var separated = FixedShape.Capsule(V(1.001m, 0, 0), F(0.5m), F(4), FixedVector3.UnitY);
        Assert(ShapeCollision.Overlaps(a, touching), "Touching capsules missed.");
        Assert(!ShapeCollision.Overlaps(a, separated), "Separated capsules collided.");
        var diagonal = FixedShape.Capsule(V(0, 0, 0), F(0.25m), F(3), V(1, 1, 0));
        Assert(ShapeCollision.Overlaps(diagonal, FixedShape.Capsule(V(0, 0, 0), F(0.25m), F(3), V(1, -1, 0))), "Crossing diagonal capsules missed.");
    }

    private static void CapsuleBox()
    {
        var box = FixedShape.Box(V(0, 0, 0), V(2, 2, 2));
        var crossing = FixedShape.Capsule(V(0, 0, 0), F(0.25m), F(6), FixedVector3.UnitY);
        var touching = FixedShape.Capsule(V(0, 2, 0), F(0.5m), F(2), FixedVector3.UnitY);
        var separated = FixedShape.Capsule(V(0, 2.001m, 0), F(0.5m), F(2), FixedVector3.UnitY);
        Assert(ShapeCollision.Overlaps(crossing, box), "Segment crossing box interior missed.");
        Assert(ShapeCollision.Overlaps(touching, box), "Capsule/box face contact missed.");
        Assert(!ShapeCollision.Overlaps(separated, box), "Separated capsule/box collided.");
        var horizontal = FixedShape.Capsule(V(3, 0, 0), F(0.5m), F(4), FixedVector3.UnitX);
        Assert(ShapeCollision.Overlaps(horizontal, box), "Capsule endpoint/box overlap missed.");
    }

    private static void Normalization()
    {
        var negativeBox = FixedShape.Box(V(0, 0, 0), V(-2, -4, -6));
        var normalBox = FixedShape.Box(V(0, 0, 0), V(2, 4, 6));
        Assert(ShapeCollision.Overlaps(negativeBox, normalBox), "Negative box dimensions were not normalized.");
        var capsule = FixedShape.Capsule(V(0, 0, 0), F(-1), F(1), FixedVector3.Zero).Normalized();
        Assert(capsule.Radius == F(1), "Negative capsule radius was not normalized.");
        Assert(capsule.Height == F(2), "Capsule height must be at least its diameter.");
        Assert(capsule.Axis == FixedVector3.UnitY, "Zero capsule axis must fall back to UnitY.");
    }

    private static void CompoundShapes()
    {
        var a = new ShapeComponent();
        a.Shapes.Add(FixedShape.Sphere(V(10, 0, 0), F(1)));
        a.Shapes.Add(FixedShape.Box(V(0, 0, 0), V(2, 2, 2)));
        var b = new ShapeComponent();
        b.Shapes.Add(FixedShape.Sphere(V(1, 0, 0), F(0.5m)));
        Assert(ShapeCollision.Overlaps(a, b), "Second shape in compound component was not tested.");
        var copy = a.DeepCopy();
        copy.Shapes[0].Center = V(100, 0, 0);
        Assert(a.Shapes[0].Center == V(10, 0, 0), "Deep copy shared shape data with its source.");
    }

    private static void DynamicForces()
    {
        CreateForceWorld(out var context, out var group, out var system);
        var entity = CreateBody(context, V(0, 0, 0));
        entity.GetComponent(0).AsForce().Mass = F(2);
        Assert(ForceUtility.AddForce(entity, 0, V(2, 0, 0)), "Dynamic force was rejected.");
        Assert(ForceUtility.AddImpulse(entity, 0, V(0, 4, 0)), "Dynamic impulse was rejected.");
        system.DeltaTime = F(0.5m);
        system.Gravity = V(0, -10, 0);
        system.Execute();
        AssertVector(entity.GetComponent(1).AsVelocity().Value, V(0.5m, -3, 0), "Dynamic integration mismatch.");
        Assert(entity.GetComponent(0).AsForce().AccumulatedForce == FixedVector3.Zero, "Force was not cleared.");
        Assert(group.ContainsEntity(entity), "Body group does not contain dynamic entity.");
    }

    private static void EnvironmentForces()
    {
        CreateForceWorld(out var context, out _, out var system);
        var environment = CreateBody(context, V(7, 8, 9));
        environment.AddComponent(2, new EnvironmentTag());
        var force = environment.GetComponent(0).AsForce();
        force.AccumulatedForce = V(100, 100, 100);
        Assert(!ForceUtility.AddForce(environment, 0, V(1, 2, 3)), "Environment accepted continuous force.");
        Assert(!ForceUtility.AddImpulse(environment, 0, V(4, 5, 6)), "Environment accepted impulse.");
        system.DeltaTime = F(1);
        system.Gravity = V(0, -10, 0);
        system.Execute();
        AssertVector(environment.GetComponent(1).AsVelocity().Value, V(7, 8, 9), "Environment velocity changed.");
        Assert(force.AccumulatedForce == FixedVector3.Zero, "Environment force was not cleared.");
        Assert(force.AccumulatedImpulse == FixedVector3.Zero, "Environment impulse was not cleared.");
    }

    private static void CreateForceWorld(
        out Context<Entity> context,
        out IGroup<Entity> group,
        out FixedForceSystem system)
    {
        context = new Context<Entity>(3, () => new Entity());
        group = context.GetGroup(Matcher<Entity>.AllOf(0, 1));
        system = new FixedForceSystem(group, 0, 1);
    }

    private static Entity CreateBody(Context<Entity> context, FixedVector3 velocity)
    {
        var entity = context.CreateEntity();
        entity.AddComponent(0, new ForceComponent());
        entity.AddComponent(1, new VelocityComponent { Value = velocity });
        return entity;
    }

    private static Fix64 F(decimal value) => (Fix64)value;
    private static Fix64 F(int value) => (Fix64)value;
    private static FixedVector3 V(decimal x, decimal y, decimal z) => new FixedVector3(F(x), F(y), F(z));
    private static FixedVector3 V(int x, int y, int z) => new FixedVector3(F(x), F(y), F(z));

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception exception)
        {
            Failures.Add("FAIL " + name + ": " + exception.Message);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertVector(FixedVector3 actual, FixedVector3 expected, string message)
    {
        Assert(actual == expected, message + $" Expected {expected}, actual {actual}.");
    }
}

internal static class TestComponentCasts
{
    public static ForceComponent AsForce(this Entitas.IComponent component) => (ForceComponent)component;
    public static VelocityComponent AsVelocity(this Entitas.IComponent component) => (VelocityComponent)component;
}
