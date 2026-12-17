using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ZTX16.VM;

/// <summary>
/// The C++ interpreter (native/ztx16vm): the same semantics as the managed one in <see cref="VmInstance"/>,
/// loaded from the ztx16vm library through a C ABI. Syscalls call back into managed code.
/// </summary>
/// <remarks>
/// Choice of interpreter: the environment variable ZTX16_VM=managed forces the managed one; otherwise the
/// native one is used when its library loads.
/// </remarks>
internal sealed unsafe partial class NativeEngine
{
    private const string Library = "ztx16vm";
    private const int AbiVersion = 1;

    private static readonly bool LibraryLoaded = Load();

    private readonly VmInstance _owner;
    private readonly VmModule _module;
    private readonly SyscallHandler[] _syscalls;
    private readonly GCHandle _self;
    private nint _vm;
    private Exception? _pendingException;

    public NativeEngine(VmInstance owner, VerifiedModule verified, SyscallHandler[] syscalls)
    {
        _owner = owner;
        _module = verified.Module;
        _syscalls = syscalls;
        _self = GCHandle.Alloc(this, GCHandleType.Weak);

        VmModule m = _module;
        _vm = ztx_create(GCHandle.ToIntPtr(_self), m.Functions.Count, m.Imports.Count, m.Classes.Count, m.Fields.Count, m.Selectors.Count, m.Strings.Count, m.Globals.Count);

        for (int i = 0; i < m.Functions.Count; i++)
        {
            VmFunction f = m.Functions[i];
            byte[] locals = new byte[f.LocalCount];
            for (int l = 0; l < locals.Length; l++)
            {
                locals[l] = (byte)f.LocalType(l);
            }

            Dictionary<int, VmType[]> maps = verified.StackMaps[i];
            int[] heads = new int[Math.Max(1, maps.Count * 2)];
            var types = new List<byte>();
            int n = 0;
            foreach (KeyValuePair<int, VmType[]> map in maps)
            {
                heads[n * 2] = map.Key;
                heads[(n * 2) + 1] = map.Value.Length;
                foreach (VmType t in map.Value)
                {
                    types.Add((byte)t);
                }

                n++;
            }

            byte[] typeBytes = types.Count == 0 ? [0] : types.ToArray();
            byte[] localBytes = locals.Length == 0 ? [0] : locals;
            byte[] code = f.Code.Length == 0 ? [0] : f.Code;
            fixed (byte* pl = localBytes, pc = code, pt = typeBytes)
            fixed (int* ph = heads)
            {
                ztx_set_function(_vm, i, f.Signature.Parameters.Count, f.Signature.Result is null ? 0 : 1, f.LocalCount, pl, pc, f.Code.Length, verified.MaxStack[i], maps.Count, ph, pt);
            }
        }

        for (int i = 0; i < m.Imports.Count; i++)
        {
            ztx_set_import(_vm, i, m.Imports[i].Signature.Parameters.Count, m.Imports[i].Signature.Result is null ? 0 : 1);
        }

        for (int i = 0; i < m.Classes.Count; i++)
        {
            VmClass c = m.Classes[i];
            byte[] fieldTypes = new byte[Math.Max(1, c.Fields.Count)];
            byte[] valueFields = new byte[fieldTypes.Length];
            for (int f = 0; f < c.Fields.Count; f++)
            {
                fieldTypes[f] = (byte)c.Fields[f];
                valueFields[f] = c.ValueFields.ContainsKey(f) ? (byte)1 : (byte)0;
            }

            int[] interfaces = c.Interfaces.Count == 0 ? [0] : c.Interfaces.ToArray();
            int[] methods = new int[Math.Max(2, c.Methods.Count * 2)];
            int k = 0;
            foreach (KeyValuePair<int, int> method in c.Methods)
            {
                methods[k++] = method.Key;
                methods[k++] = method.Value;
            }

            fixed (byte* pf = fieldTypes, pv = valueFields)
            fixed (int* pi = interfaces, pm = methods)
            {
                ztx_set_class(_vm, i, c.BaseClass, c.IsValueType ? 1 : 0, c.Fields.Count, pf, pv, c.Interfaces.Count, pi, c.Methods.Count, pm);
            }
        }

        for (int i = 0; i < m.Fields.Count; i++)
        {
            ztx_set_field(_vm, i, m.Fields[i].Class, m.Fields[i].Slot);
        }

        for (int i = 0; i < m.Selectors.Count; i++)
        {
            ztx_set_selector(_vm, i, m.Selectors[i].Signature.Parameters.Count);
        }

        for (int i = 0; i < m.Strings.Count; i++)
        {
            fixed (char* p = m.Strings[i])
            {
                ztx_set_string(_vm, i, p, m.Strings[i].Length);
            }
        }

        for (int i = 0; i < m.Globals.Count; i++)
        {
            ztx_set_global(_vm, i, (int)m.Globals[i]);
        }

        ztx_finish(_vm);
    }

    ~NativeEngine()
    {
        if (_vm != 0)
        {
            ztx_destroy(_vm);
            _vm = 0;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    /// <summary>True if the native library is present and loads.</summary>
    public static bool Available => LibraryLoaded;

    /// <summary>True if new instances run on the native interpreter.</summary>
    public static bool Enabled => LibraryLoaded && (Override ?? !string.Equals(Environment.GetEnvironmentVariable("ZTX16_VM"), "managed", StringComparison.OrdinalIgnoreCase));

    /// <summary>Tests: forces the choice for instances created on this thread (null = default).</summary>
    [ThreadStatic]
    internal static bool? Override;

    public long LastInstructionCount => ztx_last_instructions(_vm);

    public int HeapObjectCount => ztx_heap_objects(_vm);

    public long HeapBytes => ztx_heap_bytes(_vm);

    public int GarbageCollections => ztx_collections(_vm);

    public void CollectGarbage()
    {
        if (ztx_depth(_vm) != 0)
        {
            throw new InvalidOperationException("Cannot collect explicitly while code is running.");
        }

        ztx_collect(_vm);
    }

    public long Invoke(int functionIndex, ReadOnlySpan<long> args, long budget)
    {
        long result = 0;
        Trap trap = default;
        int status;
        _pendingException = null;
        fixed (long* a = args)
        {
            status = ztx_invoke(_vm, functionIndex, a, args.Length, budget, &result, &trap);
        }

        GC.KeepAlive(this);
        return status switch
        {
            0 => result,
            2 => throw new InvalidOperationException("Re-entrant invocation is not supported."),
            _ => throw TrapException(trap),
        };
    }

    // ---- syscall context ------------------------------------------------------------------

    public string? ReadString(long handle)
    {
        if (handle == 0)
        {
            return null;
        }

        if (ztx_object_info(_vm, handle, out _, out int length) != 4)
        {
            throw new ArgumentException("Argument is not a string.");
        }

        string value = new('\0', length);
        fixed (char* p = value)
        {
            ztx_object_copy(_vm, handle, p);
        }

        return value;
    }

    public int[]? ReadInt32Array(long handle)
    {
        if (handle == 0)
        {
            return null;
        }

        if (ztx_object_info(_vm, handle, out int kind, out int length) != 2 || kind != (int)VmArrayKind.Bits32)
        {
            throw new ArgumentException("Argument is not an int[].");
        }

        int[] value = new int[length];
        fixed (int* p = value)
        {
            ztx_object_copy(_vm, handle, p);
        }

        return value;
    }

    public byte[]? ReadByteArray(long handle)
    {
        if (handle == 0)
        {
            return null;
        }

        if (ztx_object_info(_vm, handle, out int kind, out int length) != 2 || kind != (int)VmArrayKind.Bits8)
        {
            throw new ArgumentException("Argument is not a byte[].");
        }

        byte[] value = new byte[length];
        fixed (byte* p = value)
        {
            ztx_object_copy(_vm, handle, p);
        }

        return value;
    }

    public long NewString(string value)
    {
        fixed (char* p = value)
        {
            return Allocated(ztx_new_object(_vm, 0, p, value.Length));
        }
    }

    public long NewInt32Array(int[] value)
    {
        fixed (int* p = value)
        {
            return Allocated(ztx_new_object(_vm, (int)VmArrayKind.Bits32, p, value.Length));
        }
    }

    public long NewByteArray(byte[] value)
    {
        fixed (byte* p = value)
        {
            return Allocated(ztx_new_object(_vm, (int)VmArrayKind.Bits8, p, value.Length));
        }
    }

    private long Allocated(long handle)
    {
        if (handle != 0)
        {
            return handle;
        }

        ztx_syscall_site(_vm, out int function, out int offset);
        throw new VmTrapException($"Out of memory (heap limit {VmHeap.LimitBytes / (1024 * 1024)} MB)", _module.Functions[function].Name, offset);
    }

    // ---- traps ----------------------------------------------------------------------------

    private Exception TrapException(in Trap trap)
    {
        string function = _module.Functions[trap.Function].Name;
        int offset = trap.Offset;
        string ClassName(long index) => _module.Classes[(int)index].Name;

        string message;
        switch (trap.Kind)
        {
            case 1: message = "Instruction budget exhausted"; break;
            case 2: message = "Integer division by zero"; break;
            case 3: message = "Integer division overflow"; break;
            case 4: message = "Call stack overflow"; break;
            case 5: message = "Value stack overflow"; break;
            case 6: message = $"Class '{ClassName(trap.A)}' has no implementation of '{_module.Selectors[(int)trap.B].Name}'"; break;
            case 7: message = "Null reference"; break;
            case 8: message = "Not an object instance"; break;
            case 9: message = $"Field of '{ClassName(trap.A)}' accessed on '{ClassName(trap.B)}'"; break;
            case 10: message = "Not a string"; break;
            case 11: message = "Not an array"; break;
            case 12: message = $"Array element access {(VmElementAccess)trap.A} does not match array storage {(VmArrayKind)trap.B}"; break;
            case 13: message = $"Array index {trap.A} out of range (length {trap.B})"; break;
            case 14: message = $"Invalid cast to '{ClassName(trap.A)}'"; break;
            case 15: message = $"Negative array length {trap.A}"; break;
            case 16: message = $"String index {trap.A} out of range (length {trap.B})"; break;
            case 17: message = (trap.A != 0 ? ReadString(trap.A) : null) ?? "Trap"; break;
            case 18: message = "Not an array of strings"; break;
            case 19:
                {
                    Exception e = _pendingException ?? new InvalidOperationException("unknown failure");
                    _pendingException = null;
                    return e is VmTrapException
                        ? e
                        : new VmTrapException($"Syscall '{_module.Imports[(int)trap.A].Name}' failed: {e.Message}", function, offset, e);
                }

            case 20: message = $"Out of memory (heap limit {VmHeap.LimitBytes / (1024 * 1024)} MB)"; break;
            case 21: message = "Not a pointer"; break;
            case 22: message = $"Cannot copy '{ClassName(trap.A)}' into '{ClassName(trap.B)}'"; break;
            default: message = $"Invalid opcode 0x{(byte)trap.A:X2}"; break;
        }

        return new VmTrapException(message, function, offset);
    }

    // ---- callbacks ----------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static long OnSyscall(nint user, int import, long* args, int count, int* failed)
    {
        var engine = (NativeEngine)GCHandle.FromIntPtr(user).Target!;
        try
        {
            return engine._syscalls[import](engine._owner, new ReadOnlySpan<long>(args, count));
        }
        catch (Exception e)
        {
            engine._pendingException = e;
            *failed = 1;
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnFormat(nint user, int kind, long value, char* buffer, int capacity)
    {
        string text = kind == (int)VmFormatKind.Single
            ? BitConverter.Int32BitsToSingle((int)value).ToString(CultureInfo.InvariantCulture)
            : BitConverter.Int64BitsToDouble(value).ToString(CultureInfo.InvariantCulture);
        int length = Math.Min(text.Length, capacity);
        text.AsSpan(0, length).CopyTo(new Span<char>(buffer, capacity));
        return length;
    }

    private static bool Load()
    {
        try
        {
            if (ztx_version() != AbiVersion)
            {
                return false;
            }

            ztx_set_callbacks(&OnSyscall, &OnFormat);
            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Trap
    {
        public int Kind;
        public int Function;
        public int Offset;
        public int Reserved;
        public long A;
        public long B;
    }

    [LibraryImport(Library)]
    private static partial int ztx_version();

    [LibraryImport(Library)]
    private static partial void ztx_set_callbacks(delegate* unmanaged[Cdecl]<nint, int, long*, int, int*, long> syscall, delegate* unmanaged[Cdecl]<nint, int, long, char*, int, int> format);

    [LibraryImport(Library)]
    private static partial nint ztx_create(nint user, int functions, int imports, int classes, int fields, int selectors, int strings, int globals);

    [LibraryImport(Library)]
    private static partial void ztx_destroy(nint vm);

    [LibraryImport(Library)]
    private static partial void ztx_set_function(nint vm, int index, int paramCount, int hasResult, int localCount, byte* localTypes, byte* code, int codeLength, int maxStack, int mapCount, int* mapHeads, byte* mapTypes);

    [LibraryImport(Library)]
    private static partial void ztx_set_import(nint vm, int index, int paramCount, int hasResult);

    [LibraryImport(Library)]
    private static partial void ztx_set_class(nint vm, int index, int baseClass, int isValueType, int fieldCount, byte* fieldTypes, byte* valueFields, int interfaceCount, int* interfaces, int methodCount, int* methods);

    [LibraryImport(Library)]
    private static partial void ztx_set_field(nint vm, int index, int cls, int slot);

    [LibraryImport(Library)]
    private static partial void ztx_set_selector(nint vm, int index, int paramCount);

    [LibraryImport(Library)]
    private static partial void ztx_set_string(nint vm, int index, char* chars, int length);

    [LibraryImport(Library)]
    private static partial void ztx_set_global(nint vm, int index, int type);

    [LibraryImport(Library)]
    private static partial void ztx_finish(nint vm);

    [LibraryImport(Library)]
    private static partial int ztx_invoke(nint vm, int function, long* args, int argCount, long budget, long* result, Trap* trap);

    [LibraryImport(Library)]
    private static partial long ztx_last_instructions(nint vm);

    [LibraryImport(Library)]
    private static partial int ztx_heap_objects(nint vm);

    [LibraryImport(Library)]
    private static partial long ztx_heap_bytes(nint vm);

    [LibraryImport(Library)]
    private static partial int ztx_collections(nint vm);

    [LibraryImport(Library)]
    private static partial int ztx_depth(nint vm);

    [LibraryImport(Library)]
    private static partial void ztx_collect(nint vm);

    [LibraryImport(Library)]
    private static partial void ztx_syscall_site(nint vm, out int function, out int offset);

    [LibraryImport(Library)]
    private static partial int ztx_object_info(nint vm, long handle, out int detail, out int length);

    [LibraryImport(Library)]
    private static partial void ztx_object_copy(nint vm, long handle, void* destination);

    [LibraryImport(Library)]
    private static partial long ztx_new_object(nint vm, int kind, void* data, int length);
}
