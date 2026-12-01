#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Passenger.Debugger.Interop.Extensions;

public static class CorDebugTypeExtensions
{
    /// <summary>Each type's parameters as first read, the type held with them: the runtime's debugger keeps every enumerator
    /// of a type's parameters until the program ends, so a type is asked once, its object kept so it is the one met again.</summary>
    private static readonly ConcurrentDictionary<ICorDebugType, ICorDebugType[]> Parameters = new(ReferenceEqualityComparer.Instance);

    extension(ICorDebugType instance)
    {
        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryEnumerateTypeParameters(Passenger.Debugger.Interop.ICorDebugTypeEnum@)" />
        public IEnumerable<ICorDebugType> EnumerateTypeParameters() => instance.TypeParameters;

        /// <summary>The type's parameters (a generic instantiation's arguments, an array's or a pointer's element), read once
        /// for each type (<see cref="Parameters"/>); none for a type of none, which its first parameter says without an enumerator.</summary>
        public ICorDebugType[] TypeParameters
        {
            get
            {
                if (instance.TryGetFirstTypeParameter(out ICorDebugType first) < 0 || first is null)
                {
                    return [];
                }
                return Parameters.GetOrAdd(instance, static type =>
                {
                    Marshal.ThrowExceptionForHR(type.TryEnumerateTypeParameters(out ICorDebugTypeEnum ppTyParEnum));
                    return [.. CorDebugEnums.Walk<ICorDebugType>(ppTyParEnum.TryNext)];
                });
            }
        }

        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryGetBase(Passenger.Debugger.Interop.ICorDebugType@)" />
        public ICorDebugType Base
        {
            get
            {
                Marshal.ThrowExceptionForHR(instance.TryGetBase(out ICorDebugType pBase));
                return pBase;
            }
        }

        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryGetClass(Passenger.Debugger.Interop.ICorDebugClass@)" />
        public ICorDebugClass Class
        {
            get
            {
                Marshal.ThrowExceptionForHR(instance.TryGetClass(out ICorDebugClass ppClass));
                return ppClass;
            }
        }

        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryGetFirstTypeParameter(Passenger.Debugger.Interop.ICorDebugType@)" />
        public ICorDebugType FirstTypeParameter
        {
            get
            {
                Marshal.ThrowExceptionForHR(instance.TryGetFirstTypeParameter(out ICorDebugType value));
                return value;
            }
        }

        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryGetRank(System.UInt32@)" />
        public int Rank
        {
            get
            {
                Marshal.ThrowExceptionForHR(instance.TryGetRank(out var pnRank));
                return checked((int)pnRank);
            }
        }

        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryGetStaticFieldValue(Passenger.Debugger.Interop.mdFieldDef,Passenger.Debugger.Interop.ICorDebugFrame,Passenger.Debugger.Interop.ICorDebugValue@)" />
        public ICorDebugValue GetStaticFieldValue(mdFieldDef fieldDef, ICorDebugFrame pFrame)
        {
            Marshal.ThrowExceptionForHR(instance.TryGetStaticFieldValue(fieldDef, pFrame, out ICorDebugValue ppValue));
            return ppValue;
        }

        /// <inheritdoc cref="M:Passenger.Debugger.Interop.ICorDebugType.TryGetType(Passenger.Debugger.Interop.CorElementType@)" />
        public CorElementType Type
        {
            get
            {
                Marshal.ThrowExceptionForHR(instance.TryGetType(out var ty));
                return ty;
            }
        }
    }
}
