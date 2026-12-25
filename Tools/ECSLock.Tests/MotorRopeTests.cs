using System;
using ECSLock.Physics;
using Entitas;
using FixMath.NET;

internal static class MotorRopeTests
{
    public static void MotorForceSpeedAndJump()
    {
        CreateWorld(out var context, out var motorSystem, out _, out _, out _);
        var body = AddBody(context, FixedShape.Sphere(V(0, 0, 0), F(0.5m)), V(0, 0, 0), false, true);
        var motor = Motor(body);
        var force = Force(body);
        var velocity = Velocity(body);
        motor.MoveIntent = V(2, 0, 0);
        motor.MoveForce = F(12);
        motor.MaxHorizontalSpeed = F(3);
        motor.JumpImpulse = F(7);
        motor.IsGrounded = true;
        motor.JumpRequested = true;
        velocity.Value = V(9, -1, 0);

        motorSystem.Execute();

        AssertVector(force.AccumulatedForce, V(12, 0, 0), "Motor did not apply its horizontal force.");
        AssertVector(force.AccumulatedImpulse, V(0, 7, 0), "Grounded jump impulse was not applied.");
        AssertVector(velocity.Value, V(3, -1, 0), "Horizontal speed limit changed the wrong components.");
        Assert(motor.Facing == FixedVector3.UnitX, "Movement did not update rope facing.");
        Assert(!motor.JumpRequested, "Jump edge was not consumed.");
    }

    public static void GroundFrictionStopsWithoutReversing()
    {
        CreateWorld(out var context, out var motorSystem, out _, out var forceSystem, out _);
        var body = AddBody(context, FixedShape.Sphere(V(0, 0, 0), F(0.5m)), V(0, 0, 0), false, true);
        var motor = Motor(body);
        motor.MoveIntent = FixedVector3.Zero;
        motor.IsGrounded = true;
        motor.GroundFriction = F(5);
        Velocity(body).Value = V(1, 0, 0);
        Force(body).Mass = F(2);
        motorSystem.DeltaTime = F(0.2m);
        forceSystem.DeltaTime = F(0.2m);
        forceSystem.Gravity = FixedVector3.Zero;

        motorSystem.Execute();
        AssertVector(Force(body).AccumulatedForce, V(-10, 0, 0), "Ground friction force mismatch.");
        forceSystem.Execute();
        var remainingSpeed = Fix64.Abs(Velocity(body).Value.X);
        Assert(remainingSpeed <= Fix64.FromRaw(1),
            "Friction did not stop within one fixed-point unit.");
        Assert(Velocity(body).Value.Y == Fix64.Zero && Velocity(body).Value.Z == Fix64.Zero,
            "Ground friction changed a non-horizontal velocity component.");

        motorSystem.Execute();
        forceSystem.Execute();
        Assert(Velocity(body).Value.X >= Fix64.Zero, "Friction reversed the character.");
        Assert(Fix64.Abs(Velocity(body).Value.X) <= remainingSpeed,
            "Friction increased the residual speed instead of dissipating it.");
    }

    public static void EnvironmentMotorRejectsForce()
    {
        CreateWorld(out var context, out var motorSystem, out _, out _, out _);
        var body = AddBody(context, FixedShape.Sphere(V(0, 0, 0), F(1)), V(0, 0, 0), true, true);
        var motor = Motor(body);
        var force = Force(body);
        motor.MoveIntent = FixedVector3.UnitX;
        motor.JumpRequested = true;
        motor.IsGrounded = true;
        force.AccumulatedForce = V(5, 6, 7);
        force.AccumulatedImpulse = V(1, 2, 3);
        Velocity(body).Value = V(7, 8, 9);

        motorSystem.Execute();

        Assert(force.AccumulatedForce == FixedVector3.Zero, "Environment retained motor force.");
        Assert(force.AccumulatedImpulse == FixedVector3.Zero, "Environment retained motor impulse.");
        AssertVector(Velocity(body).Value, V(7, 8, 9), "Environment motor changed velocity.");
        Assert(!motor.JumpRequested, "Environment jump request was not consumed.");
    }

    public static void RaycastShapesAndNearestEntity()
    {
        Assert(ShapeRaycast.Raycast(
            FixedShape.Sphere(V(0, 0, 0), F(1)),
            V(-3, 0, 0), FixedVector3.UnitX, F(10), out var sphereDistance), "Sphere ray missed.");
        AssertNear(sphereDistance, F(2), "Sphere hit distance mismatch.");

        Assert(ShapeRaycast.Raycast(
            FixedShape.Box(V(5, 0, 0), V(2, 2, 2)),
            V(0, 0, 0), FixedVector3.UnitX, F(10), out var boxDistance), "Box ray missed.");
        AssertNear(boxDistance, F(4), "Box hit distance mismatch.");

        var capsule = FixedShape.Capsule(V(0, 0, 0), F(1), F(4), FixedVector3.UnitY);
        Assert(ShapeRaycast.Raycast(
            capsule, V(-5, 0, 0), FixedVector3.UnitX, F(10), out var sideDistance), "Capsule side ray missed.");
        AssertNear(sideDistance, F(4), "Capsule side distance mismatch.");
        Assert(ShapeRaycast.Raycast(
            capsule, V(0, 5, 0), -FixedVector3.UnitY, F(10), out var capDistance), "Capsule cap ray missed.");
        AssertNear(capDistance, F(3), "Capsule cap distance mismatch.");

        CreateWorld(out var context, out _, out _, out _, out _);
        AddBody(context, FixedShape.Sphere(V(5, 0, 0), F(1)), V(5, 0, 0), false, false);
        var near = AddBody(context, FixedShape.Box(V(2, 0, 0), V(2, 2, 2)), V(2, 0, 0), false, false);
        var targets = context.GetGroup(Matcher<Entity>.AllOf(0)).GetEntities();
        Assert(ShapeRaycast.Raycast(
            targets, 0, FixedVector3.Zero, FixedVector3.UnitX, F(20), null, out var hit),
            "Entity ray did not hit a shape.");
        Assert(hit.Entity == near, "Raycast did not select the nearest entity.");
        AssertNear(hit.Distance, F(1), "Nearest entity distance mismatch.");
        AssertVector(hit.Point, V(1, 0, 0), "Raycast hit point mismatch.");
    }

    public static void RopeFliesAndConnectsToEnvironment()
    {
        CreateWorld(out var context, out _, out var ropeSystem, out _, out _);
        var owner = AddBody(context, FixedShape.Sphere(V(0, 0, 0), F(0.5m)), V(0, 0, 0), false, true);
        var target = AddBody(context, FixedShape.Sphere(V(3, 0, 0), F(0.5m)), V(3, 0, 0), true, false);
        var rope = Rope(owner);
        rope.Speed = F(2);
        rope.Range = F(10);
        rope.RestLength = F(2);
        rope.SpringStrength = F(10);
        rope.Damping = Fix64.Zero;
        rope.FireRequested = true;
        ropeSystem.DeltaTime = Fix64.One;

        ropeSystem.Execute();
        Assert(rope.IsFiring && !rope.IsConnected, "Rope did not enter its firing state.");
        AssertVector(rope.Tip, V(2, 0, 0), "Rope tip did not advance by one fixed segment.");

        ropeSystem.Execute();
        Assert(rope.IsConnected && !rope.IsFiring, "Rope did not attach after crossing the target.");
        Assert(rope.Target == target, "Rope attached to the wrong target.");
        AssertVector(rope.Tip, V(2.5m, 0, 0), "Rope did not attach at the sphere surface.");
        AssertVector(Force(owner).AccumulatedForce, V(5, 0, 0), "Attached rope did not pull its owner.");
        Assert(Force(target).AccumulatedForce == FixedVector3.Zero, "Environment anchor received a reaction force.");

        rope.FireRequested = true;
        ropeSystem.Execute();
        Assert(!rope.IsConnected && !rope.IsFiring && rope.Target == null, "Rope toggle did not release the link.");
    }

    public static void RopeSpringAndDampingApplyOppositeForces()
    {
        CreateWorld(out var context, out _, out var ropeSystem, out _, out _);
        var owner = AddBody(context, FixedShape.Sphere(V(0, 0, 0), F(0.5m)), V(0, 0, 0), false, true);
        var target = AddBody(context, FixedShape.Sphere(V(5, 0, 0), F(0.5m)), V(5, 0, 0), false, false);
        var rope = Rope(owner);
        rope.IsConnected = true;
        rope.Target = target;
        rope.TargetOffset = V(-0.5m, 0, 0);
        rope.Tip = V(4.5m, 0, 0);
        rope.RestLength = F(1);
        rope.SpringStrength = F(10);
        rope.Damping = F(3);
        Velocity(owner).Value = V(-2, 0, 0);

        ropeSystem.Execute();

        // Extension = 3.5, separating speed = 2, force = 10*3.5 + 3*2 = 41.
        AssertVector(Force(owner).AccumulatedForce, V(41, 0, 0), "Damped spring force on owner mismatch.");
        AssertVector(Force(target).AccumulatedForce, V(-41, 0, 0), "Dynamic target did not receive opposite force.");
    }

    public static void GroundedMotorSlidesAndJumps()
    {
        CreateWorld(out var context, out var motorSystem, out _, out var forceSystem, out var movementSystem);
        AddBody(context, FixedShape.Box(V(0, -0.5m, 0), V(100, 1, 100)), V(0, -0.5m, 0), true, false);
        var player = AddBody(context, FixedShape.Sphere(V(0, 2, 0), F(0.5m)), V(0, 2, 0), false, true);
        var motor = Motor(player);
        motor.MoveIntent = FixedVector3.UnitX;
        motor.MoveForce = F(10);
        motor.MaxHorizontalSpeed = F(2);
        forceSystem.Gravity = V(0, -9.81m, 0);
        forceSystem.DeltaTime = F(0.02m);
        movementSystem.DeltaTime = F(0.02m);

        for (var tick = 0; tick < 150; tick++)
        {
            motorSystem.Execute();
            forceSystem.Execute();
            movementSystem.Execute();
        }

        Assert(motor.IsGrounded, "Motor was not marked grounded after landing.");
        AssertNear(Position(player).Value.Y, F(0.5m), "Motor landed at the wrong height.");
        Assert(Position(player).Value.X > F(1), "Ground contact prevented horizontal movement.");
        Assert(Velocity(player).Value.X > Fix64.Zero, "Landing cleared horizontal motor velocity.");
        AssertNear(Velocity(player).Value.Y, Fix64.Zero, "Grounded motor retained vertical velocity.");

        motor.JumpRequested = true;
        motorSystem.Execute();
        forceSystem.Execute();
        movementSystem.Execute();
        Assert(!motor.IsGrounded, "Jump did not leave the grounded state.");
        Assert(Position(player).Value.Y > F(0.5m), "Jump impulse did not move the character upward.");
        Assert(Velocity(player).Value.Y > Fix64.Zero, "Jump impulse did not produce upward velocity.");
    }

    private static void CreateWorld(
        out Context<Entity> context,
        out MotorSystem motor,
        out RopeSystem rope,
        out FixedForceSystem force,
        out FixedMovementSystem movement)
    {
        context = new Context<Entity>(7, () => new Entity());
        motor = new MotorSystem(
            context.GetGroup(Matcher<Entity>.AllOf(5, 0, 3, 2)),
            5,
            3,
            2);
        rope = new RopeSystem(
            context.GetGroup(Matcher<Entity>.AllOf(6, 0, 1, 2, 3)),
            context.GetGroup(Matcher<Entity>.AllOf(0)),
            6,
            0,
            1,
            2,
            3,
            5);
        force = new FixedForceSystem(context.GetGroup(Matcher<Entity>.AllOf(3, 2)), 3, 2);
        movement = new FixedMovementSystem(
            context.GetGroup(Matcher<Entity>.AllOf(0, 1, 2)),
            context.GetGroup(Matcher<Entity>.AllOf(0, 4)),
            0,
            1,
            2,
            5);
    }

    private static Entity AddBody(
        Context<Entity> context,
        FixedShape fixedShape,
        FixedVector3 position,
        bool environment,
        bool motorized)
    {
        var entity = context.CreateEntity();
        var shapes = new ShapeComponent();
        shapes.Shapes.Add(fixedShape);
        entity.AddComponent(0, shapes);
        entity.AddComponent(1, new PositionComponent { Value = position });
        entity.AddComponent(2, new VelocityComponent());
        entity.AddComponent(3, new ForceComponent());
        if (environment)
        {
            entity.AddComponent(4, new EnvironmentTag());
        }

        if (motorized)
        {
            entity.AddComponent(5, new MotorComponent());
            entity.AddComponent(6, new RopeComponent());
        }

        return entity;
    }

    private static MotorComponent Motor(Entity entity) => (MotorComponent)entity.GetComponent(5);
    private static RopeComponent Rope(Entity entity) => (RopeComponent)entity.GetComponent(6);
    private static PositionComponent Position(Entity entity) => (PositionComponent)entity.GetComponent(1);
    private static VelocityComponent Velocity(Entity entity) => (VelocityComponent)entity.GetComponent(2);
    private static ForceComponent Force(Entity entity) => (ForceComponent)entity.GetComponent(3);
    private static Fix64 F(decimal value) => (Fix64)value;
    private static Fix64 F(int value) => (Fix64)value;
    private static FixedVector3 V(decimal x, decimal y, decimal z) => new FixedVector3(F(x), F(y), F(z));
    private static FixedVector3 V(int x, int y, int z) => new FixedVector3(F(x), F(y), F(z));

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertNear(Fix64 actual, Fix64 expected, string message)
    {
        Assert(Fix64.Abs(actual - expected) <= F(0.002m),
            message + $" Expected {expected}, actual {actual}.");
    }

    private static void AssertVector(FixedVector3 actual, FixedVector3 expected, string message)
    {
        Assert(actual == expected, message + $" Expected {expected}, actual {actual}.");
    }
}
