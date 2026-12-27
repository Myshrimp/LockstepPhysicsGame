using System;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Gives a command a stable network name. Rename the class freely, but never
    /// reuse or change this name without incrementing the protocol version.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class LockstepCommandAttribute : Attribute
    {
        public string Name { get; }

        public LockstepCommandAttribute(string name)
        {
            Name = name;
        }
    }
}
