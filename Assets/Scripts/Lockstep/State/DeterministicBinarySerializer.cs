using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Entitas;
using FixMath.NET;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Schema-based binary serialization for tagged state and commands.
    /// Only deterministic primitives, Fix64, arrays, List<T>, Entity references
    /// (snapshots only), and public-field classes/structs are accepted.
    /// </summary>
    internal static class DeterministicBinarySerializer
    {
        public static byte[] Serialize(object value, bool allowEntityReferences)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream))
                {
                    WriteValue(writer, value, value.GetType(), allowEntityReferences);
                    writer.Flush();
                    return stream.ToArray();
                }
            }
        }

        public static object Deserialize(
            byte[] payload,
            Type type,
            Func<int, Entity> entityResolver,
            bool allowEntityReferences)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            using (var stream = new MemoryStream(payload, false))
            {
                using (var reader = new BinaryReader(stream))
                {
                    var result = ReadValue(reader, type, entityResolver, allowEntityReferences);
                    if (stream.Position != stream.Length)
                    {
                        throw new InvalidDataException("Unexpected trailing data for " + type.FullName + ".");
                    }

                    return result;
                }
            }
        }

        private static void WriteValue(
            BinaryWriter writer,
            object value,
            Type declaredType,
            bool allowEntityReferences)
        {
            if (declaredType == typeof(Fix64))
            {
                writer.Write(((Fix64)value).RawValue);
                return;
            }

            if (typeof(Entity).IsAssignableFrom(declaredType))
            {
                if (!allowEntityReferences)
                {
                    throw new NotSupportedException("Commands cannot contain Entity references; store creationIndex instead.");
                }

                var entity = (Entity)value;
                writer.Write(entity != null);
                if (entity != null)
                {
                    if (!entity.isEnabled)
                    {
                        throw new InvalidOperationException("A tagged state references a destroyed entity.");
                    }

                    writer.Write(entity.creationIndex);
                }

                return;
            }

            if (declaredType.IsEnum)
            {
                WritePrimitive(writer, Convert.ChangeType(value, Enum.GetUnderlyingType(declaredType)), Enum.GetUnderlyingType(declaredType));
                return;
            }

            if (IsSupportedPrimitive(declaredType))
            {
                WritePrimitive(writer, value, declaredType);
                return;
            }

            if (IsForbiddenNumber(declaredType))
            {
                throw new NotSupportedException(declaredType.Name + " is not allowed in deterministic data; use Fix64.");
            }

            if (!declaredType.IsValueType)
            {
                writer.Write(value != null);
                if (value == null)
                {
                    return;
                }
            }
            else if (value == null)
            {
                throw new NotSupportedException("Nullable deterministic values are not supported.");
            }

            if (declaredType == typeof(string))
            {
                writer.Write((string)value);
                return;
            }

            if (declaredType != value.GetType())
            {
                throw new NotSupportedException("Polymorphic deterministic fields are not supported: " + declaredType.FullName + ".");
            }

            if (declaredType.IsArray)
            {
                var array = (Array)value;
                var elementType = declaredType.GetElementType();
                writer.Write(array.Length);
                foreach (var element in array)
                {
                    WriteValue(writer, element, elementType, allowEntityReferences);
                }

                return;
            }

            if (TryGetListElementType(declaredType, out var listElementType))
            {
                var list = (IList)value;
                writer.Write(list.Count);
                foreach (var element in list)
                {
                    WriteValue(writer, element, listElementType, allowEntityReferences);
                }

                return;
            }

            if (typeof(IDictionary).IsAssignableFrom(declaredType)
                || (declaredType.IsGenericType && declaredType.GetGenericTypeDefinition() == typeof(IDictionary<,>)))
            {
                throw new NotSupportedException("Dictionaries have no canonical iteration order; use a sorted array or List<T>.");
            }

            if (typeof(IEnumerable).IsAssignableFrom(declaredType))
            {
                throw new NotSupportedException("Only arrays and List<T> are supported deterministic collections.");
            }

            var fields = GetSerializableFields(declaredType);
            for (var i = 0; i < fields.Length; i++)
            {
                WriteValue(writer, fields[i].GetValue(value), fields[i].FieldType, allowEntityReferences);
            }
        }

        private static object ReadValue(
            BinaryReader reader,
            Type type,
            Func<int, Entity> entityResolver,
            bool allowEntityReferences)
        {
            if (type == typeof(Fix64))
            {
                return Fix64.FromRaw(reader.ReadInt64());
            }

            if (typeof(Entity).IsAssignableFrom(type))
            {
                if (!allowEntityReferences)
                {
                    throw new NotSupportedException("Commands cannot contain Entity references.");
                }

                if (!reader.ReadBoolean())
                {
                    return null;
                }

                var creationIndex = reader.ReadInt32();
                var entity = entityResolver?.Invoke(creationIndex);
                if (entity == null)
                {
                    throw new InvalidDataException("Snapshot entity reference cannot be resolved: " + creationIndex + ".");
                }

                return entity;
            }

            if (type.IsEnum)
            {
                var underlyingType = Enum.GetUnderlyingType(type);
                return Enum.ToObject(type, ReadPrimitive(reader, underlyingType));
            }

            if (IsSupportedPrimitive(type))
            {
                return ReadPrimitive(reader, type);
            }

            if (IsForbiddenNumber(type))
            {
                throw new NotSupportedException(type.Name + " is not allowed in deterministic data; use Fix64.");
            }

            if (!type.IsValueType && !reader.ReadBoolean())
            {
                return null;
            }

            if (type == typeof(string))
            {
                return reader.ReadString();
            }

            if (type.IsArray)
            {
                var length = ReadCollectionLength(reader);
                var elementType = type.GetElementType();
                var array = Array.CreateInstance(elementType, length);
                for (var i = 0; i < length; i++)
                {
                    array.SetValue(ReadValue(reader, elementType, entityResolver, allowEntityReferences), i);
                }

                return array;
            }

            if (TryGetListElementType(type, out var listElementType))
            {
                var count = ReadCollectionLength(reader);
                var list = (IList)Activator.CreateInstance(type);
                for (var i = 0; i < count; i++)
                {
                    list.Add(ReadValue(reader, listElementType, entityResolver, allowEntityReferences));
                }

                return list;
            }

            object instance;
            try
            {
                instance = Activator.CreateInstance(type, true);
            }
            catch (MissingMethodException exception)
            {
                throw new NotSupportedException(type.FullName + " needs a parameterless constructor.", exception);
            }

            var fields = GetSerializableFields(type);
            for (var i = 0; i < fields.Length; i++)
            {
                fields[i].SetValue(instance, ReadValue(reader, fields[i].FieldType, entityResolver, allowEntityReferences));
            }

            return instance;
        }

        private static int ReadCollectionLength(BinaryReader reader)
        {
            var length = reader.ReadInt32();
            if (length < 0)
            {
                throw new InvalidDataException("A deterministic collection has a negative length.");
            }

            return length;
        }

        private static FieldInfo[] GetSerializableFields(Type type)
        {
            if (type.IsInterface || type.IsAbstract || type.IsGenericTypeDefinition)
            {
                throw new NotSupportedException("Unsupported deterministic type: " + type.FullName + ".");
            }

            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
            Array.Sort(fields, (a, b) => string.CompareOrdinal(
                a.DeclaringType.FullName + "." + a.Name,
                b.DeclaringType.FullName + "." + b.Name));
            for (var i = 0; i < fields.Length; i++)
            {
                if (fields[i].IsInitOnly || fields[i].IsLiteral)
                {
                    throw new NotSupportedException("Deterministic fields must be mutable public fields: " + fields[i].Name + ".");
                }
            }

            return fields;
        }

        private static bool TryGetListElementType(Type type, out Type elementType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                elementType = type.GetGenericArguments()[0];
                return true;
            }

            elementType = null;
            return false;
        }

        private static bool IsSupportedPrimitive(Type type)
        {
            return type == typeof(bool)
                || type == typeof(byte)
                || type == typeof(sbyte)
                || type == typeof(short)
                || type == typeof(ushort)
                || type == typeof(int)
                || type == typeof(uint)
                || type == typeof(long)
                || type == typeof(ulong)
                || type == typeof(char);
        }

        private static bool IsForbiddenNumber(Type type)
        {
            return type == typeof(float) || type == typeof(double) || type == typeof(decimal);
        }

        private static void WritePrimitive(BinaryWriter writer, object value, Type type)
        {
            if (type == typeof(bool)) writer.Write((bool)value);
            else if (type == typeof(byte)) writer.Write((byte)value);
            else if (type == typeof(sbyte)) writer.Write((sbyte)value);
            else if (type == typeof(short)) writer.Write((short)value);
            else if (type == typeof(ushort)) writer.Write((ushort)value);
            else if (type == typeof(int)) writer.Write((int)value);
            else if (type == typeof(uint)) writer.Write((uint)value);
            else if (type == typeof(long)) writer.Write((long)value);
            else if (type == typeof(ulong)) writer.Write((ulong)value);
            else if (type == typeof(char)) writer.Write((ushort)(char)value);
            else throw new NotSupportedException(type.FullName);
        }

        private static object ReadPrimitive(BinaryReader reader, Type type)
        {
            if (type == typeof(bool)) return reader.ReadBoolean();
            if (type == typeof(byte)) return reader.ReadByte();
            if (type == typeof(sbyte)) return reader.ReadSByte();
            if (type == typeof(short)) return reader.ReadInt16();
            if (type == typeof(ushort)) return reader.ReadUInt16();
            if (type == typeof(int)) return reader.ReadInt32();
            if (type == typeof(uint)) return reader.ReadUInt32();
            if (type == typeof(long)) return reader.ReadInt64();
            if (type == typeof(ulong)) return reader.ReadUInt64();
            if (type == typeof(char)) return (char)reader.ReadUInt16();
            throw new NotSupportedException(type.FullName);
        }
    }
}
