using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ECSLock.Lockstep
{
    public sealed class LockstepCommandRegistry
    {
        private readonly Dictionary<string, Type> _typesByName = new Dictionary<string, Type>(StringComparer.Ordinal);
        private readonly Dictionary<Type, string> _namesByType = new Dictionary<Type, string>();

        public IReadOnlyCollection<string> CommandNames => _typesByName.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray();

        public void AutoRegisterLoaded(IEnumerable<string> assemblyNames)
        {
            if (assemblyNames == null)
            {
                throw new ArgumentNullException(nameof(assemblyNames));
            }

            var names = new HashSet<string>(assemblyNames, StringComparer.Ordinal);
            var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => names.Contains(assembly.GetName().Name))
                .OrderBy(assembly => assembly.FullName, StringComparer.Ordinal);
            AutoRegister(assemblies);
        }

        public void AutoRegister(
            IEnumerable<Assembly> assemblies,
            Func<Type, bool> predicate = null)
        {
            if (assemblies == null)
            {
                throw new ArgumentNullException(nameof(assemblies));
            }

            foreach (var assembly in assemblies)
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    var details = string.Join(Environment.NewLine, exception.LoaderExceptions
                        .Where(error => error != null)
                        .Select(error => error.Message));
                    throw new InvalidOperationException("Cannot inspect commands in " + assembly.FullName + "." + Environment.NewLine + details, exception);
                }

                foreach (var type in types.OrderBy(type => type.FullName, StringComparer.Ordinal))
                {
                    if ((predicate == null || predicate(type))
                        && type.IsDefined(typeof(LockstepCommandAttribute), false))
                    {
                        Register(type);
                    }
                }
            }
        }

        public void Register<T>() where T : ILockstepCommand
        {
            Register(typeof(T));
        }

        public void Register(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            if (type.IsAbstract || type.IsInterface || !typeof(ILockstepCommand).IsAssignableFrom(type))
            {
                throw new InvalidOperationException(type.FullName + " must be a concrete ILockstepCommand.");
            }

            var attribute = type.GetCustomAttribute<LockstepCommandAttribute>(false);
            if (attribute == null || string.IsNullOrWhiteSpace(attribute.Name))
            {
                throw new InvalidOperationException(type.FullName + " needs a non-empty LockstepCommandAttribute name.");
            }

            if (type.GetConstructor(Type.EmptyTypes) == null)
            {
                throw new InvalidOperationException(type.FullName + " needs a public parameterless constructor.");
            }

            if (_typesByName.TryGetValue(attribute.Name, out var existing))
            {
                if (existing != type)
                {
                    throw new InvalidOperationException("Duplicate lockstep command name: " + attribute.Name + ".");
                }

                return;
            }

            _typesByName.Add(attribute.Name, type);
            _namesByType.Add(type, attribute.Name);
        }

        public ILockstepCommand Create(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (!_typesByName.TryGetValue(name, out var type))
            {
                throw new InvalidOperationException("Unregistered lockstep command: " + name + ".");
            }

            return (ILockstepCommand)Activator.CreateInstance(type);
        }

        public Type GetType(string name)
        {
            if (name == null || !_typesByName.TryGetValue(name, out var type))
            {
                throw new InvalidOperationException("Unregistered lockstep command: " + name + ".");
            }

            return type;
        }

        public string GetName(Type type)
        {
            if (type == null || !_namesByType.TryGetValue(type, out var name))
            {
                throw new InvalidOperationException("Command type has not been registered: " + type?.FullName + ".");
            }

            return name;
        }
    }
}
