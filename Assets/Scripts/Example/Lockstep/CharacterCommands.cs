using ECSLock.Lockstep;
using ECSLock.Physics;

namespace ECSLock.Example.Lockstep
{
    [LockstepCommand("character.move")]
    public sealed class SetMotorMoveCommand : ILockstepCommand
    {
        public int EntityId;
        public long XRaw;
        public long YRaw;
        public long ZRaw;

        public void Execute(LockstepCommandContext context)
        {
            var motor = context.FindEntity(EntityId)?.GetLockstepComponent<MotorComponent>();
            if (motor != null)
            {
                motor.MoveIntent = FixedVector3.FromRaw(XRaw, YRaw, ZRaw);
            }
        }
    }

    [LockstepCommand("character.jump")]
    public sealed class RequestJumpCommand : ILockstepCommand
    {
        public int EntityId;

        public void Execute(LockstepCommandContext context)
        {
            var motor = context.FindEntity(EntityId)?.GetLockstepComponent<MotorComponent>();
            if (motor != null)
            {
                motor.JumpRequested = true;
            }
        }
    }

    [LockstepCommand("character.rope.toggle")]
    public sealed class ToggleRopeCommand : ILockstepCommand
    {
        public int EntityId;

        public void Execute(LockstepCommandContext context)
        {
            var rope = context.FindEntity(EntityId)?.GetLockstepComponent<RopeComponent>();
            if (rope != null)
            {
                rope.FireRequested = true;
            }
        }
    }
}
