namespace ECSLock.Lockstep
{
    /// <summary>
    /// A deterministic intent applied at a specific simulation frame.
    /// Implementations must have a parameterless constructor for reflection activation.
    /// </summary>
    public interface ILockstepCommand
    {
        void Execute(LockstepCommandContext context);
    }
}
