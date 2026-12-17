// ZTX16 VM interpreter and heap in C++: a port of src/ZTX16.VM/VmInstance.cs and VmHeap.cs.
// The managed side (src/ZTX16.VM/NativeEngine.cs) loads the verified module through the C ABI
// below, runs exports with ztx_invoke and formats trap messages from the ZtxTrap codes.
// Semantics must match the managed interpreter exactly: the whole test suite runs on both.

#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <cmath>
#include <vector>
#include <algorithm>

#if defined(_WIN32)
#define ZTX_API extern "C" __declspec(dllexport)
#else
#define ZTX_API extern "C" __attribute__((visibility("default")))
#endif

#define LIKELY(x) __builtin_expect(!!(x), 1)
#define UNLIKELY(x) __builtin_expect(!!(x), 0)

namespace {

enum : uint8_t { T_I32 = 1, T_I64, T_F32, T_F64, T_REF };
enum : uint8_t { AK_8 = 1, AK_16, AK_32, AK_64, AK_F32, AK_F64, AK_REF };
enum : uint8_t { EA_I8 = 1, EA_U8, EA_I16, EA_U16, EA_I32, EA_I64, EA_F32, EA_F64, EA_REF };
enum : uint8_t { OBJ_INSTANCE = 1, OBJ_ARRAY, OBJ_POINTER, OBJ_STRING };
enum : uint8_t { PK_CELL = 0, PK_FIELD, PK_ELEMENT, PK_GLOBAL };
enum : uint8_t { FK_I32 = 1, FK_U32, FK_I64, FK_U64, FK_F32, FK_F64, FK_CHAR, FK_BOOL };

// Trap kinds; NativeEngine.cs turns them into the managed interpreter's messages.
enum : int32_t {
    TRAP_NONE = 0,
    TRAP_BUDGET,
    TRAP_DIV_ZERO,
    TRAP_DIV_OVERFLOW,
    TRAP_CALL_DEPTH,
    TRAP_VALUE_STACK,
    TRAP_NO_IMPLEMENTATION, // a = class, b = selector
    TRAP_NULL,
    TRAP_NOT_INSTANCE,
    TRAP_FIELD_OWNER,       // a = owner class, b = object class
    TRAP_NOT_STRING,
    TRAP_NOT_ARRAY,
    TRAP_ACCESS_MISMATCH,   // a = access, b = array kind
    TRAP_INDEX,             // a = index, b = length
    TRAP_CAST,              // a = class
    TRAP_NEGATIVE_LENGTH,   // a = length
    TRAP_STRING_INDEX,      // a = index, b = length
    TRAP_USER,              // a = message string handle or 0
    TRAP_NOT_STRING_ARRAY,
    TRAP_SYSCALL,           // a = import; the managed side holds the exception
    TRAP_OUT_OF_MEMORY,
    TRAP_NOT_POINTER,
    TRAP_COPY_MISMATCH,     // a = source class, b = destination class
    TRAP_INVALID_OPCODE,    // a = opcode
};

enum Op : uint8_t {
    Nop = 0x00, ConstI32 = 0x01, ConstI64 = 0x02, ConstF32 = 0x03, ConstF64 = 0x04, ConstNull = 0x05,
    LoadLocal = 0x10, StoreLocal = 0x11, LoadGlobal = 0x12, StoreGlobal = 0x13,
    Dup = 0x18, Pop = 0x19, Swap = 0x1A,
    AddI32 = 0x20, SubI32, MulI32, DivI32, RemI32, NegI32, AndI32, OrI32, XorI32, NotI32, ShlI32, ShrI32, ShrUnI32, DivUnI32, RemUnI32,
    AddI64 = 0x30, SubI64, MulI64, DivI64, RemI64, NegI64, AndI64, OrI64, XorI64, NotI64, ShlI64, ShrI64, ShrUnI64, DivUnI64, RemUnI64,
    AddF32 = 0x40, SubF32, MulF32, DivF32, RemF32, NegF32,
    AddF64 = 0x48, SubF64, MulF64, DivF64, RemF64, NegF64,
    EqI32 = 0x50, LtI32, GtI32, LtUnI32, GtUnI32,
    EqI64 = 0x58, LtI64, GtI64, LtUnI64, GtUnI64,
    EqF32 = 0x60, LtF32, GtF32, LtUnF32, GtUnF32,
    EqF64 = 0x68, LtF64, GtF64, LtUnF64, GtUnF64, EqRef = 0x6D,
    I32ToI64 = 0x70, U32ToI64, I64ToI32, I32ToF32, I32ToF64, I64ToF32, I64ToF64, F32ToI32, F32ToI64, F64ToI32, F64ToI64,
    F32ToF64 = 0x7B, F64ToF32, I32ToI8, I32ToU8, I32ToI16, I32ToU16 = 0x80, U64ToF64, F32ToU64, F64ToU64, F32ToU32, F64ToU32,
    Branch = 0x90, BranchIfTrue, BranchIfFalse,
    Call = 0x98, Syscall = 0x99, Return = 0x9A,
    New = 0xA0, LoadField, StoreField, CallVirtual, IsInstance, CastClass,
    NewArray = 0xA8, LoadElement, StoreElement, ArrayLength, LoadString,
    StringLength = 0xB0, StringCharAt, StringConcat, StringEquals, StringConcatArray,
    Hash = 0xB8, ValueEquals, Trap, ToText,
    Clone = 0xC0, CopyInto, MaterializeLocal, MaterializeField, MaterializeGlobal, MaterializeElement,
    NewCell = 0xC8, FieldPointer, ElementPointer, GlobalPointer, LoadIndirect, StoreIndirect,
};

constexpr int MaxCallDepth = 256;
constexpr int StackSlots = 64 * 1024;
constexpr int64_t LimitBytes = 32LL * 1024 * 1024;
constexpr int64_t CollectionThresholdBytes = 4LL * 1024 * 1024;

struct Obj {
    uint8_t type;
    uint8_t marked;
    uint8_t kind;   // array kind, pointer kind
    uint8_t access; // pointer access
    int32_t n;      // instance class, array length, string length, pointer index
    int64_t size;   // accounted bytes
    int64_t target; // pointer target
    int64_t value;  // cell contents
    // payload follows: fields, elements or UTF-16 code units

    int64_t* fields() { return reinterpret_cast<int64_t*>(this + 1); }
    template <typename T> T* data() { return reinterpret_cast<T*>(this + 1); }
    char16_t* chars() { return reinterpret_cast<char16_t*>(this + 1); }
};

struct Function {
    int paramCount = 0;
    bool hasResult = false;
    int localCount = 0;
    std::vector<uint8_t> localTypes;
    std::vector<uint8_t> code;
    int maxStack = 0;
    std::vector<int32_t> mapAt; // per code offset: index into maps, or -1
    std::vector<std::vector<uint8_t>> maps;
};

struct Class {
    int base = 0xFFFF;
    bool isValueType = false;
    std::vector<uint8_t> fieldTypes;
    std::vector<uint8_t> valueField; // per slot: 1 if it holds a nested value-type instance
    std::vector<int32_t> interfaces;
    std::vector<uint64_t> assignable; // bitset of classes this class is assignable to
    std::vector<std::pair<int32_t, int32_t>> methods; // selector -> function, sorted

    bool AssignableTo(int cls) const { return (assignable[cls >> 6] >> (cls & 63)) & 1; }

    int Method(int selector) const {
        auto it = std::lower_bound(methods.begin(), methods.end(), std::make_pair(selector, INT32_MIN));
        return it != methods.end() && it->first == selector ? it->second : -1;
    }
};

struct Import {
    int paramCount = 0;
    bool hasResult = false;
};

struct FieldInfo {
    int cls = 0;
    int slot = 0;
};

} // namespace

typedef int64_t (*ZtxSyscallFn)(void* user, int32_t import, int64_t* args, int32_t count, int32_t* failed);
typedef int32_t (*ZtxFormatFn)(void* user, int32_t kind, int64_t value, char16_t* buffer, int32_t capacity);

struct ZtxTrap {
    int32_t kind;
    int32_t function;
    int32_t offset;
    int32_t reserved;
    int64_t a;
    int64_t b;
};

static ZtxSyscallFn g_syscall = nullptr;
static ZtxFormatFn g_format = nullptr;

struct ZtxVm {
    void* user = nullptr;
    std::vector<Function> functions;
    std::vector<Import> imports;
    std::vector<Class> classes;
    std::vector<FieldInfo> fieldInfo;
    std::vector<int> selectorParams;
    std::vector<std::vector<char16_t>> literals;
    std::vector<uint8_t> globalTypes;
    std::vector<int64_t> globals;
    std::vector<int64_t> stringHandles;

    int64_t* stack = nullptr;
    int frameFunction[MaxCallDepth + 2] = {};
    int frameBase[MaxCallDepth + 2] = {};
    int framePc[MaxCallDepth + 2] = {};
    int frameResumePc[MaxCallDepth + 2] = {};
    int64_t frameConstructed[MaxCallDepth + 2] = {};
    int depth = 0;
    int64_t budget = INT64_MAX;
    int64_t lastInstructions = 0;
    std::vector<int64_t> temporaryRoots;

    // heap
    std::vector<Obj*> objects;
    std::vector<int32_t> freeList;
    std::vector<Obj*> markStack;
    int64_t liveBytes = 0;
    int64_t allocatedSinceCollection = 0;
    int32_t collections = 0;

    ZtxTrap trap = {};
    int syscallFunction = 0;
    int syscallOffset = 0;

    ~ZtxVm() {
        for (Obj* o : objects) free(o);
        free(stack);
    }

    // ---- traps -------------------------------------------------------------------------

    void Fail(int kind, int function, int offset, int64_t a = 0, int64_t b = 0) {
        if (trap.kind == TRAP_NONE) {
            trap.kind = kind;
            trap.function = function;
            trap.offset = offset;
            trap.a = a;
            trap.b = b;
        }
    }

    // ---- heap --------------------------------------------------------------------------

    Obj* Get(int64_t handle) { return objects[static_cast<size_t>(handle - 1)]; }

    int64_t Add(Obj* obj) {
        int32_t index;
        if (!freeList.empty()) {
            index = freeList.back();
            freeList.pop_back();
            objects[index] = obj;
        } else {
            index = static_cast<int32_t>(objects.size());
            objects.push_back(obj);
        }
        liveBytes += obj->size;
        allocatedSinceCollection += obj->size;
        return index + 1LL;
    }

    // Allocates an object with `payload` bytes after the header; returns 0 (and traps) when out of memory.
    int64_t Allocate(uint8_t type, int64_t size, size_t payload, int fn, int offset, Obj** out) {
        if (allocatedSinceCollection + size > CollectionThresholdBytes || liveBytes + size > LimitBytes) {
            Collect();
            if (liveBytes + size > LimitBytes) {
                Fail(TRAP_OUT_OF_MEMORY, fn, offset);
                return 0;
            }
        }
        Obj* obj = static_cast<Obj*>(calloc(1, sizeof(Obj) + payload));
        obj->type = type;
        obj->size = size;
        *out = obj;
        return Add(obj);
    }

    int64_t NewInstance(int cls, int fn, int offset) {
        int count = static_cast<int>(classes[cls].fieldTypes.size());
        Obj* obj;
        int64_t h = Allocate(OBJ_INSTANCE, 32 + 8LL * count, 8 * static_cast<size_t>(count), fn, offset, &obj);
        if (h) obj->n = cls;
        return h;
    }

    static int ElementSize(int kind) {
        switch (kind) {
        case AK_8: return 1;
        case AK_16: return 2;
        case AK_32: case AK_F32: return 4;
        default: return 8;
        }
    }

    int64_t NewArrayOf(int kind, int length, int fn, int offset) {
        int es = ElementSize(kind);
        Obj* obj;
        int64_t h = Allocate(OBJ_ARRAY, 32 + static_cast<int64_t>(length) * es, static_cast<size_t>(length) * es, fn, offset, &obj);
        if (h) {
            obj->kind = static_cast<uint8_t>(kind);
            obj->n = length;
        }
        return h;
    }

    int64_t NewString(const char16_t* chars, int length, int fn, int offset) {
        Obj* obj;
        int64_t h = Allocate(OBJ_STRING, 32 + 2LL * length, 2 * static_cast<size_t>(length), fn, offset, &obj);
        if (h) {
            obj->n = length;
            if (length) memcpy(obj->chars(), chars, 2 * static_cast<size_t>(length));
        }
        return h;
    }

    int64_t NewPointer(int kind, int64_t target, int index, int access, int fn, int offset) {
        Obj* obj;
        int64_t h = Allocate(OBJ_POINTER, 48, 0, fn, offset, &obj);
        if (h) {
            obj->kind = static_cast<uint8_t>(kind);
            obj->target = target;
            obj->n = index;
            obj->access = static_cast<uint8_t>(access);
        }
        return h;
    }

    void Push(Obj* obj) {
        if (!obj->marked) {
            obj->marked = 1;
            markStack.push_back(obj);
        }
    }

    void MarkRoot(int64_t handle) {
        if (handle != 0) Push(Get(handle));
    }

    void TraceAndSweep() {
        while (!markStack.empty()) {
            Obj* obj = markStack.back();
            markStack.pop_back();
            switch (obj->type) {
            case OBJ_INSTANCE: {
                const std::vector<uint8_t>& types = classes[obj->n].fieldTypes;
                int64_t* f = obj->fields();
                for (size_t i = 0; i < types.size(); i++)
                    if (types[i] == T_REF && f[i] != 0) Push(Get(f[i]));
                break;
            }
            case OBJ_POINTER:
                if (obj->kind == PK_FIELD || obj->kind == PK_ELEMENT) Push(Get(obj->target));
                else if (obj->kind == PK_CELL && obj->access == EA_REF && obj->value != 0) Push(Get(obj->value));
                break;
            case OBJ_ARRAY:
                if (obj->kind == AK_REF) {
                    int64_t* e = obj->data<int64_t>();
                    for (int i = 0; i < obj->n; i++)
                        if (e[i] != 0) Push(Get(e[i]));
                }
                break;
            default:
                break;
            }
        }

        for (size_t i = 0; i < objects.size(); i++) {
            Obj* obj = objects[i];
            if (!obj) continue;
            if (obj->marked) {
                obj->marked = 0;
            } else {
                liveBytes -= obj->size;
                free(obj);
                objects[i] = nullptr;
                freeList.push_back(static_cast<int32_t>(i));
            }
        }

        allocatedSinceCollection = 0;
        collections++;
    }

    int CalleeOwnedOperands(const Function& f, int pc) {
        const uint8_t* c = f.code.data();
        int operand = c[pc + 1] | (c[pc + 2] << 8);
        switch (c[pc]) {
        case Call: return functions[operand].paramCount;
        case CallVirtual: return selectorParams[operand];
        case New: return functions[c[pc + 3] | (c[pc + 4] << 8)].paramCount - 1;
        default: return 0;
        }
    }

    void Collect() {
        for (int64_t h : stringHandles) MarkRoot(h);
        for (int64_t h : temporaryRoots) MarkRoot(h);
        for (size_t g = 0; g < globals.size(); g++)
            if (globalTypes[g] == T_REF) MarkRoot(globals[g]);

        for (int frame = 1; frame <= depth; frame++) {
            const Function& f = functions[frameFunction[frame]];
            int base = frameBase[frame];
            for (int i = 0; i < f.localCount; i++)
                if (f.localTypes[i] == T_REF) MarkRoot(stack[base + i]);

            int pc = framePc[frame];
            int mapIndex = f.mapAt[pc];
            if (mapIndex < 0) continue;
            const std::vector<uint8_t>& map = f.maps[mapIndex];
            int count = static_cast<int>(map.size()) - (frame < depth ? CalleeOwnedOperands(f, pc) : 0);
            int operandBase = base + f.localCount;
            for (int i = 0; i < count; i++)
                if (map[i] == T_REF) MarkRoot(stack[operandBase + i]);
        }

        TraceAndSweep();
    }

    // ---- checked access ----------------------------------------------------------------

    Obj* Deref(int64_t h, int fn, int off) {
        if (UNLIKELY(h == 0)) {
            Fail(TRAP_NULL, fn, off);
            return nullptr;
        }
        return Get(h);
    }

    Obj* Instance(int64_t h, int fn, int off) {
        Obj* o = Deref(h, fn, off);
        if (o && UNLIKELY(o->type != OBJ_INSTANCE)) {
            Fail(TRAP_NOT_INSTANCE, fn, off);
            return nullptr;
        }
        return o;
    }

    Obj* FieldOwner(int64_t h, int field, int fn, int off) {
        Obj* o = Instance(h, fn, off);
        if (!o) return nullptr;
        int owner = fieldInfo[field].cls;
        if (UNLIKELY(!classes[o->n].AssignableTo(owner))) {
            Fail(TRAP_FIELD_OWNER, fn, off, owner, o->n);
            return nullptr;
        }
        return o;
    }

    Obj* StringOf(int64_t h, int fn, int off) {
        Obj* o = Deref(h, fn, off);
        if (o && UNLIKELY(o->type != OBJ_STRING)) {
            Fail(TRAP_NOT_STRING, fn, off);
            return nullptr;
        }
        return o;
    }

    static int StorageOf(int access) {
        switch (access) {
        case EA_I8: case EA_U8: return AK_8;
        case EA_I16: case EA_U16: return AK_16;
        case EA_I32: return AK_32;
        case EA_I64: return AK_64;
        case EA_F32: return AK_F32;
        case EA_F64: return AK_F64;
        default: return AK_REF;
        }
    }

    Obj* ArrayOf(int64_t h, int access, int fn, int off) {
        Obj* o = Deref(h, fn, off);
        if (!o) return nullptr;
        if (UNLIKELY(o->type != OBJ_ARRAY)) {
            Fail(TRAP_NOT_ARRAY, fn, off);
            return nullptr;
        }
        if (UNLIKELY(o->kind != StorageOf(access))) {
            Fail(TRAP_ACCESS_MISMATCH, fn, off, access, o->kind);
            return nullptr;
        }
        return o;
    }

    bool CheckIndex(Obj* a, int index, int fn, int off) {
        if (UNLIKELY(static_cast<uint32_t>(index) >= static_cast<uint32_t>(a->n))) {
            Fail(TRAP_INDEX, fn, off, index, a->n);
            return false;
        }
        return true;
    }

    static int64_t EF32(float v) { int32_t i; memcpy(&i, &v, 4); return i; }
    static float F32(int64_t s) { int32_t i = static_cast<int32_t>(s); float v; memcpy(&v, &i, 4); return v; }
    static int64_t EF64(double v) { int64_t i; memcpy(&i, &v, 8); return i; }
    static double F64(int64_t s) { double v; memcpy(&v, &s, 8); return v; }

    bool LoadElementAt(Obj* a, int index, int access, int fn, int off, int64_t* out) {
        if (!CheckIndex(a, index, fn, off)) return false;
        switch (access) {
        case EA_I8: *out = static_cast<int8_t>(a->data<uint8_t>()[index]); break;
        case EA_U8: *out = a->data<uint8_t>()[index]; break;
        case EA_I16: *out = static_cast<int16_t>(a->data<uint16_t>()[index]); break;
        case EA_U16: *out = a->data<uint16_t>()[index]; break;
        case EA_I32: *out = a->data<int32_t>()[index]; break;
        case EA_F32: *out = EF32(a->data<float>()[index]); break;
        case EA_F64: *out = EF64(a->data<double>()[index]); break;
        default: *out = a->data<int64_t>()[index]; break;
        }
        return true;
    }

    bool StoreElementAt(Obj* a, int index, int64_t value, int access, int fn, int off) {
        if (!CheckIndex(a, index, fn, off)) return false;
        switch (access) {
        case EA_I8: case EA_U8: a->data<uint8_t>()[index] = static_cast<uint8_t>(value); break;
        case EA_I16: case EA_U16: a->data<uint16_t>()[index] = static_cast<uint16_t>(value); break;
        case EA_I32: a->data<int32_t>()[index] = static_cast<int32_t>(value); break;
        case EA_F32: a->data<float>()[index] = F32(value); break;
        case EA_F64: a->data<double>()[index] = F64(value); break;
        default: a->data<int64_t>()[index] = value; break;
        }
        return true;
    }

    Obj* Pointer(int64_t h, int fn, int off) {
        Obj* o = Deref(h, fn, off);
        if (o && UNLIKELY(o->type != OBJ_POINTER)) {
            Fail(TRAP_NOT_POINTER, fn, off);
            return nullptr;
        }
        return o;
    }

    bool LoadIndirectAt(Obj* p, int access, int fn, int off, int64_t* out) {
        switch (p->kind) {
        case PK_CELL: *out = p->value; return true;
        case PK_FIELD: *out = Get(p->target)->fields()[p->n]; return true;
        case PK_GLOBAL: *out = globals[p->n]; return true;
        default: {
            Obj* a = ArrayOf(p->target, access, fn, off);
            return a && LoadElementAt(a, p->n, access, fn, off, out);
        }
        }
    }

    bool StoreIndirectAt(Obj* p, int64_t value, int access, int fn, int off) {
        int64_t narrowed;
        switch (p->access) {
        case EA_I8: narrowed = static_cast<int8_t>(value); break;
        case EA_U8: narrowed = static_cast<uint8_t>(value); break;
        case EA_I16: narrowed = static_cast<int16_t>(value); break;
        case EA_U16: narrowed = static_cast<uint16_t>(value); break;
        default: narrowed = value; break;
        }
        switch (p->kind) {
        case PK_CELL: p->value = narrowed; return true;
        case PK_FIELD: Get(p->target)->fields()[p->n] = narrowed; return true;
        case PK_GLOBAL: globals[p->n] = narrowed; return true;
        default: {
            Obj* a = ArrayOf(p->target, access, fn, off);
            return a && StoreElementAt(a, p->n, value, access, fn, off);
        }
        }
    }

    bool IsInstanceOf(int64_t h, int cls) {
        Obj* o = Get(h);
        return o->type == OBJ_INSTANCE && classes[o->n].AssignableTo(cls);
    }

    // ---- value types -------------------------------------------------------------------

    int64_t CloneValue(int64_t handle, int fn, int off) {
        if (handle == 0) return 0;
        Obj* source = Instance(handle, fn, off);
        if (!source) return 0;
        int64_t copy = NewInstance(source->n, fn, off);
        if (!copy) return 0;
        temporaryRoots.push_back(copy);
        CopyValue(copy, handle, fn, off);
        temporaryRoots.pop_back();
        return trap.kind ? 0 : copy;
    }

    bool CopyValue(int64_t destinationHandle, int64_t sourceHandle, int fn, int off) {
        if (sourceHandle != 0 && sourceHandle == destinationHandle) return true;
        Obj* destination = Get(destinationHandle);
        const Class& cls = classes[destination->n];
        Obj* source = nullptr;
        if (sourceHandle != 0) {
            source = Instance(sourceHandle, fn, off);
            if (!source) return false;
            if (source->n != destination->n) {
                Fail(TRAP_COPY_MISMATCH, fn, off, source->n, destination->n);
                return false;
            }
        }

        int count = static_cast<int>(cls.fieldTypes.size());
        for (int i = 0; i < count; i++) {
            int64_t value = source ? source->fields()[i] : 0;
            if (cls.valueField[i]) {
                int64_t nested = destination->fields()[i];
                if (nested != 0) {
                    if (!CopyValue(nested, value, fn, off)) return false;
                    continue;
                }
                value = CloneValue(value, fn, off);
                if (trap.kind) return false;
            }
            destination->fields()[i] = value;
        }
        return true;
    }

    static int32_t StableStringHash(const Obj* s) {
        uint32_t hash = 2166136261u;
        const char16_t* c = const_cast<Obj*>(s)->chars();
        for (int i = 0; i < s->n; i++) hash = (hash ^ c[i]) * 16777619u;
        return static_cast<int32_t>(hash);
    }

    int32_t ReferenceHash(int64_t handle) {
        if (handle == 0) return 0;
        Obj* o = Get(handle);
        if (o->type == OBJ_STRING) return StableStringHash(o);
        if (o->type == OBJ_INSTANCE && classes[o->n].isValueType) {
            const Class& cls = classes[o->n];
            uint32_t hash = static_cast<uint32_t>(o->n);
            for (size_t i = 0; i < cls.fieldTypes.size(); i++) {
                int64_t f = o->fields()[i];
                int32_t part = cls.fieldTypes[i] == T_REF ? ReferenceHash(f) : (static_cast<int32_t>(f) ^ static_cast<int32_t>(f >> 32));
                hash = hash * 31u + static_cast<uint32_t>(part);
            }
            return static_cast<int32_t>(hash);
        }
        return static_cast<int32_t>(static_cast<uint32_t>(static_cast<int32_t>(handle)) * static_cast<uint32_t>(-1640531535));
    }

    static bool SameChars(Obj* a, Obj* b) {
        return a->n == b->n && memcmp(a->chars(), b->chars(), 2 * static_cast<size_t>(a->n)) == 0;
    }

    bool ReferenceValueEquals(int64_t a, int64_t b) {
        if (a == b) return true;
        Obj* x = a == 0 ? nullptr : Get(a);
        Obj* y = b == 0 ? nullptr : Get(b);
        if (x && y && x->type == OBJ_STRING && y->type == OBJ_STRING) return SameChars(x, y);

        Obj* ix = x && x->type == OBJ_INSTANCE ? x : nullptr;
        Obj* iy = y && y->type == OBJ_INSTANCE ? y : nullptr;
        if ((!ix && !iy) || (ix && !classes[ix->n].isValueType) || (iy && !classes[iy->n].isValueType) || (ix && iy && ix->n != iy->n))
            return false;

        const Class& cls = classes[(ix ? ix : iy)->n];
        for (size_t i = 0; i < cls.fieldTypes.size(); i++) {
            int64_t fx = ix ? ix->fields()[i] : 0, fy = iy ? iy->fields()[i] : 0;
            bool equal = cls.fieldTypes[i] == T_REF ? ReferenceValueEquals(fx, fy) : fx == fy;
            if (!equal) return false;
        }
        return true;
    }

    // ---- formatting --------------------------------------------------------------------

    static int FormatUnsigned(uint64_t v, char16_t* buf) {
        char16_t tmp[24];
        int n = 0;
        do {
            tmp[n++] = static_cast<char16_t>(u'0' + v % 10);
            v /= 10;
        } while (v);
        for (int i = 0; i < n; i++) buf[i] = tmp[n - 1 - i];
        return n;
    }

    static int FormatSigned(int64_t v, char16_t* buf) {
        if (v < 0) {
            buf[0] = u'-';
            return 1 + FormatUnsigned(0 - static_cast<uint64_t>(v), buf + 1);
        }
        return FormatUnsigned(static_cast<uint64_t>(v), buf);
    }

    int64_t FormatText(int kind, int64_t v, int fn, int off) {
        char16_t buf[64];
        int n;
        switch (kind) {
        case FK_I32: n = FormatSigned(static_cast<int32_t>(v), buf); break;
        case FK_U32: n = FormatUnsigned(static_cast<uint32_t>(v), buf); break;
        case FK_I64: n = FormatSigned(v, buf); break;
        case FK_U64: n = FormatUnsigned(static_cast<uint64_t>(v), buf); break;
        case FK_CHAR: buf[0] = static_cast<char16_t>(v); n = 1; break;
        case FK_F32: case FK_F64: n = g_format(user, kind, v, buf, 64); break;
        default:
            if (static_cast<int32_t>(v) != 0) { memcpy(buf, u"True", 8); n = 4; }
            else { memcpy(buf, u"False", 10); n = 5; }
            break;
        }
        return NewString(buf, n, fn, off);
    }

    // ---- interpreter -------------------------------------------------------------------

    int PushFrame(int fnIndex, int base, int64_t constructed, int callerFn, int callerOff) {
        (void)callerFn;
        (void)callerOff;
        const Function& f = functions[fnIndex];
        if (depth + 1 > MaxCallDepth) {
            Fail(TRAP_CALL_DEPTH, fnIndex, 0);
            return -1;
        }
        int sp = base + f.localCount;
        if (sp + f.maxStack > StackSlots) {
            Fail(TRAP_VALUE_STACK, fnIndex, 0);
            return -1;
        }
        int frame = ++depth;
        frameFunction[frame] = fnIndex;
        frameBase[frame] = base;
        frameConstructed[frame] = constructed;
        int extra = f.localCount - f.paramCount;
        if (extra) memset(stack + base + f.paramCount, 0, 8 * static_cast<size_t>(extra));
        return sp;
    }

    static int32_t RdI32(const uint8_t* p) { int32_t v; memcpy(&v, p, 4); return v; }
    static int64_t RdI64(const uint8_t* p) { int64_t v; memcpy(&v, p, 8); return v; }
    static int RdU16(const uint8_t* p) { return p[0] | (p[1] << 8); }

    static int32_t I32(int64_t s) { return static_cast<int32_t>(s); }

    static int32_t SatI32(double x) {
        if (x != x) return 0;
        if (x >= 2147483648.0) return INT32_MAX;
        if (x <= -2147483648.0) return INT32_MIN;
        return static_cast<int32_t>(x);
    }
    static int64_t SatI64(double x) {
        if (x != x) return 0;
        if (x >= 9223372036854775808.0) return INT64_MAX;
        if (x <= -9223372036854775808.0) return INT64_MIN;
        return static_cast<int64_t>(x);
    }
    static uint32_t SatU32(double x) {
        if (!(x > -1.0)) return 0;
        if (x >= 4294967296.0) return UINT32_MAX;
        return static_cast<uint32_t>(x);
    }
    static uint64_t SatU64(double x) {
        if (!(x > -1.0)) return 0;
        if (x >= 18446744073709551616.0) return UINT64_MAX;
        return static_cast<uint64_t>(x);
    }

    // Runs entry function `entry` whose arguments occupy stack[0..]. Returns false on a trap.
    bool Execute(int entry) {
        int entryDepth = depth;
        int fnIndex = entry;
        int base = 0;
        int sp = PushFrame(fnIndex, base, 0, entry, 0);
        if (sp < 0) return false;
        int frame = depth;
        const Function* function = &functions[fnIndex];
        int64_t* s = stack;
        const uint8_t* code = function->code.data();
        int pc = 0;
        int64_t bud = budget;

#define TRAP(...) do { budget = bud; Fail(__VA_ARGS__); return false; } while (0)
#define CHECK() do { if (UNLIKELY(trap.kind)) { budget = bud; return false; } } while (0)
#define SAFEPOINT() do { framePc[frame] = start; budget = bud; } while (0)

        for (;;) {
            int start = pc;
            if (UNLIKELY(--bud < 0)) {
                bud = 0;
                TRAP(TRAP_BUDGET, fnIndex, start);
            }

            uint8_t op = code[pc++];
            switch (op) {
            case Nop: break;

            case ConstI32: s[sp++] = RdI32(code + pc); pc += 4; break;
            case ConstI64: s[sp++] = RdI64(code + pc); pc += 8; break;
            case ConstF32: s[sp++] = RdI32(code + pc); pc += 4; break;
            case ConstF64: s[sp++] = RdI64(code + pc); pc += 8; break;

            case LoadLocal: s[sp++] = s[base + RdU16(code + pc)]; pc += 2; break;
            case StoreLocal: s[base + RdU16(code + pc)] = s[--sp]; pc += 2; break;
            case LoadGlobal: s[sp++] = globals[RdU16(code + pc)]; pc += 2; break;
            case StoreGlobal: globals[RdU16(code + pc)] = s[--sp]; pc += 2; break;

            case Dup: s[sp] = s[sp - 1]; sp++; break;
            case Pop: sp--; break;
            case Swap: { int64_t t = s[sp - 1]; s[sp - 1] = s[sp - 2]; s[sp - 2] = t; break; }

            // i32
            case AddI32: sp--; s[sp - 1] = static_cast<int32_t>(static_cast<uint32_t>(s[sp - 1]) + static_cast<uint32_t>(s[sp])); break;
            case SubI32: sp--; s[sp - 1] = static_cast<int32_t>(static_cast<uint32_t>(s[sp - 1]) - static_cast<uint32_t>(s[sp])); break;
            case MulI32: sp--; s[sp - 1] = static_cast<int32_t>(static_cast<uint32_t>(s[sp - 1]) * static_cast<uint32_t>(s[sp])); break;
            case DivI32: {
                sp--;
                int32_t a = I32(s[sp - 1]), b = I32(s[sp]);
                if (UNLIKELY(b == 0)) TRAP(TRAP_DIV_ZERO, fnIndex, start);
                if (UNLIKELY(a == INT32_MIN && b == -1)) TRAP(TRAP_DIV_OVERFLOW, fnIndex, start);
                s[sp - 1] = a / b;
                break;
            }
            case RemI32: {
                sp--;
                int32_t a = I32(s[sp - 1]), b = I32(s[sp]);
                if (UNLIKELY(b == 0)) TRAP(TRAP_DIV_ZERO, fnIndex, start);
                s[sp - 1] = b == -1 ? 0 : a % b;
                break;
            }
            case NegI32: s[sp - 1] = static_cast<int32_t>(0u - static_cast<uint32_t>(s[sp - 1])); break;
            case AndI32: sp--; s[sp - 1] = I32(s[sp - 1]) & I32(s[sp]); break;
            case OrI32: sp--; s[sp - 1] = I32(s[sp - 1]) | I32(s[sp]); break;
            case XorI32: sp--; s[sp - 1] = I32(s[sp - 1]) ^ I32(s[sp]); break;
            case NotI32: s[sp - 1] = ~I32(s[sp - 1]); break;
            case ShlI32: sp--; s[sp - 1] = static_cast<int32_t>(static_cast<uint32_t>(s[sp - 1]) << (I32(s[sp]) & 31)); break;
            case ShrI32: sp--; s[sp - 1] = I32(s[sp - 1]) >> (I32(s[sp]) & 31); break;
            case ShrUnI32: sp--; s[sp - 1] = static_cast<int32_t>(static_cast<uint32_t>(s[sp - 1]) >> (I32(s[sp]) & 31)); break;
            case DivUnI32:
            case RemUnI32: {
                sp--;
                uint32_t a = static_cast<uint32_t>(s[sp - 1]), b = static_cast<uint32_t>(s[sp]);
                if (UNLIKELY(b == 0)) TRAP(TRAP_DIV_ZERO, fnIndex, start);
                s[sp - 1] = static_cast<int32_t>(op == DivUnI32 ? a / b : a % b);
                break;
            }
            case DivUnI64:
            case RemUnI64: {
                sp--;
                uint64_t a = static_cast<uint64_t>(s[sp - 1]), b = static_cast<uint64_t>(s[sp]);
                if (UNLIKELY(b == 0)) TRAP(TRAP_DIV_ZERO, fnIndex, start);
                s[sp - 1] = static_cast<int64_t>(op == DivUnI64 ? a / b : a % b);
                break;
            }

            // i64
            case AddI64: sp--; s[sp - 1] = static_cast<int64_t>(static_cast<uint64_t>(s[sp - 1]) + static_cast<uint64_t>(s[sp])); break;
            case SubI64: sp--; s[sp - 1] = static_cast<int64_t>(static_cast<uint64_t>(s[sp - 1]) - static_cast<uint64_t>(s[sp])); break;
            case MulI64: sp--; s[sp - 1] = static_cast<int64_t>(static_cast<uint64_t>(s[sp - 1]) * static_cast<uint64_t>(s[sp])); break;
            case DivI64: {
                sp--;
                int64_t a = s[sp - 1], b = s[sp];
                if (UNLIKELY(b == 0)) TRAP(TRAP_DIV_ZERO, fnIndex, start);
                if (UNLIKELY(a == INT64_MIN && b == -1)) TRAP(TRAP_DIV_OVERFLOW, fnIndex, start);
                s[sp - 1] = a / b;
                break;
            }
            case RemI64: {
                sp--;
                int64_t a = s[sp - 1], b = s[sp];
                if (UNLIKELY(b == 0)) TRAP(TRAP_DIV_ZERO, fnIndex, start);
                s[sp - 1] = b == -1 ? 0 : a % b;
                break;
            }
            case NegI64: s[sp - 1] = static_cast<int64_t>(0ull - static_cast<uint64_t>(s[sp - 1])); break;
            case AndI64: sp--; s[sp - 1] &= s[sp]; break;
            case OrI64: sp--; s[sp - 1] |= s[sp]; break;
            case XorI64: sp--; s[sp - 1] ^= s[sp]; break;
            case NotI64: s[sp - 1] = ~s[sp - 1]; break;
            case ShlI64: sp--; s[sp - 1] = static_cast<int64_t>(static_cast<uint64_t>(s[sp - 1]) << (I32(s[sp]) & 63)); break;
            case ShrI64: sp--; s[sp - 1] = s[sp - 1] >> (I32(s[sp]) & 63); break;
            case ShrUnI64: sp--; s[sp - 1] = static_cast<int64_t>(static_cast<uint64_t>(s[sp - 1]) >> (I32(s[sp]) & 63)); break;

            // f32
            case AddF32: sp--; s[sp - 1] = EF32(F32(s[sp - 1]) + F32(s[sp])); break;
            case SubF32: sp--; s[sp - 1] = EF32(F32(s[sp - 1]) - F32(s[sp])); break;
            case MulF32: sp--; s[sp - 1] = EF32(F32(s[sp - 1]) * F32(s[sp])); break;
            case DivF32: sp--; s[sp - 1] = EF32(F32(s[sp - 1]) / F32(s[sp])); break;
            case RemF32: sp--; s[sp - 1] = EF32(fmodf(F32(s[sp - 1]), F32(s[sp]))); break;
            case NegF32: s[sp - 1] = EF32(-F32(s[sp - 1])); break;

            // f64
            case AddF64: sp--; s[sp - 1] = EF64(F64(s[sp - 1]) + F64(s[sp])); break;
            case SubF64: sp--; s[sp - 1] = EF64(F64(s[sp - 1]) - F64(s[sp])); break;
            case MulF64: sp--; s[sp - 1] = EF64(F64(s[sp - 1]) * F64(s[sp])); break;
            case DivF64: sp--; s[sp - 1] = EF64(F64(s[sp - 1]) / F64(s[sp])); break;
            case RemF64: sp--; s[sp - 1] = EF64(fmod(F64(s[sp - 1]), F64(s[sp]))); break;
            case NegF64: s[sp - 1] = EF64(-F64(s[sp - 1])); break;

            // comparisons
            case EqI32: sp--; s[sp - 1] = I32(s[sp - 1]) == I32(s[sp]); break;
            case LtI32: sp--; s[sp - 1] = I32(s[sp - 1]) < I32(s[sp]); break;
            case GtI32: sp--; s[sp - 1] = I32(s[sp - 1]) > I32(s[sp]); break;
            case LtUnI32: sp--; s[sp - 1] = static_cast<uint32_t>(s[sp - 1]) < static_cast<uint32_t>(s[sp]); break;
            case GtUnI32: sp--; s[sp - 1] = static_cast<uint32_t>(s[sp - 1]) > static_cast<uint32_t>(s[sp]); break;
            case EqI64: sp--; s[sp - 1] = s[sp - 1] == s[sp]; break;
            case LtI64: sp--; s[sp - 1] = s[sp - 1] < s[sp]; break;
            case GtI64: sp--; s[sp - 1] = s[sp - 1] > s[sp]; break;
            case LtUnI64: sp--; s[sp - 1] = static_cast<uint64_t>(s[sp - 1]) < static_cast<uint64_t>(s[sp]); break;
            case GtUnI64: sp--; s[sp - 1] = static_cast<uint64_t>(s[sp - 1]) > static_cast<uint64_t>(s[sp]); break;
            case EqF32: sp--; s[sp - 1] = F32(s[sp - 1]) == F32(s[sp]); break;
            case LtF32: sp--; s[sp - 1] = F32(s[sp - 1]) < F32(s[sp]); break;
            case GtF32: sp--; s[sp - 1] = F32(s[sp - 1]) > F32(s[sp]); break;
            case LtUnF32: sp--; s[sp - 1] = !(F32(s[sp - 1]) >= F32(s[sp])); break;
            case GtUnF32: sp--; s[sp - 1] = !(F32(s[sp - 1]) <= F32(s[sp])); break;
            case EqF64: sp--; s[sp - 1] = F64(s[sp - 1]) == F64(s[sp]); break;
            case LtF64: sp--; s[sp - 1] = F64(s[sp - 1]) < F64(s[sp]); break;
            case GtF64: sp--; s[sp - 1] = F64(s[sp - 1]) > F64(s[sp]); break;
            case LtUnF64: sp--; s[sp - 1] = !(F64(s[sp - 1]) >= F64(s[sp])); break;
            case GtUnF64: sp--; s[sp - 1] = !(F64(s[sp - 1]) <= F64(s[sp])); break;

            // conversions (saturating like .NET 9+, NaN -> 0)
            case I32ToI64: s[sp - 1] = I32(s[sp - 1]); break;
            case U32ToI64: s[sp - 1] = static_cast<uint32_t>(s[sp - 1]); break;
            case I64ToI32: s[sp - 1] = I32(s[sp - 1]); break;
            case I32ToF32: s[sp - 1] = EF32(static_cast<float>(I32(s[sp - 1]))); break;
            case I32ToF64: s[sp - 1] = EF64(static_cast<double>(I32(s[sp - 1]))); break;
            case I64ToF32: s[sp - 1] = EF32(static_cast<float>(s[sp - 1])); break;
            case I64ToF64: s[sp - 1] = EF64(static_cast<double>(s[sp - 1])); break;
            case F32ToI32: s[sp - 1] = SatI32(F32(s[sp - 1])); break;
            case F32ToI64: s[sp - 1] = SatI64(F32(s[sp - 1])); break;
            case F64ToI32: s[sp - 1] = SatI32(F64(s[sp - 1])); break;
            case F64ToI64: s[sp - 1] = SatI64(F64(s[sp - 1])); break;
            case F32ToF64: s[sp - 1] = EF64(static_cast<double>(F32(s[sp - 1]))); break;
            case F64ToF32: s[sp - 1] = EF32(static_cast<float>(F64(s[sp - 1]))); break;
            case I32ToI8: s[sp - 1] = static_cast<int8_t>(s[sp - 1]); break;
            case I32ToU8: s[sp - 1] = static_cast<uint8_t>(s[sp - 1]); break;
            case I32ToI16: s[sp - 1] = static_cast<int16_t>(s[sp - 1]); break;
            case I32ToU16: s[sp - 1] = static_cast<uint16_t>(s[sp - 1]); break;
            case U64ToF64: s[sp - 1] = EF64(static_cast<double>(static_cast<uint64_t>(s[sp - 1]))); break;
            case F32ToU64: s[sp - 1] = static_cast<int64_t>(SatU64(F32(s[sp - 1]))); break;
            case F64ToU64: s[sp - 1] = static_cast<int64_t>(SatU64(F64(s[sp - 1]))); break;
            case F32ToU32: s[sp - 1] = static_cast<int32_t>(SatU32(F32(s[sp - 1]))); break;
            case F64ToU32: s[sp - 1] = static_cast<int32_t>(SatU32(F64(s[sp - 1]))); break;

            // control flow
            case Branch: pc = RdI32(code + pc); break;
            case BranchIfTrue: pc = I32(s[--sp]) != 0 ? RdI32(code + pc) : pc + 4; break;
            case BranchIfFalse: pc = I32(s[--sp]) == 0 ? RdI32(code + pc) : pc + 4; break;

            case Call:
            case CallVirtual:
            case New: {
                SAFEPOINT();
                int callee;
                int calleeBase;
                int64_t constructed = 0;
                if (op == Call) {
                    callee = RdU16(code + pc);
                    pc += 2;
                    calleeBase = sp - functions[callee].paramCount;
                } else if (op == CallVirtual) {
                    int selector = RdU16(code + pc);
                    pc += 2;
                    calleeBase = sp - selectorParams[selector];
                    Obj* receiver = Instance(s[calleeBase], fnIndex, start);
                    CHECK();
                    callee = classes[receiver->n].Method(selector);
                    if (UNLIKELY(callee < 0)) TRAP(TRAP_NO_IMPLEMENTATION, fnIndex, start, receiver->n, selector);
                } else {
                    int cls = RdU16(code + pc);
                    callee = RdU16(code + pc + 2);
                    pc += 4;
                    int argCount = functions[callee].paramCount - 1;
                    constructed = NewInstance(cls, fnIndex, start);
                    CHECK();
                    calleeBase = sp - argCount;
                    memmove(s + calleeBase + 1, s + calleeBase, 8 * static_cast<size_t>(argCount));
                    s[calleeBase] = constructed;
                }

                frameResumePc[frame] = pc;
                sp = PushFrame(callee, calleeBase, constructed, fnIndex, start);
                if (sp < 0) { budget = bud; return false; }
                frame = depth;
                fnIndex = callee;
                base = calleeBase;
                function = &functions[callee];
                code = function->code.data();
                pc = 0;
                break;
            }

            case ConstNull: s[sp++] = 0; break;
            case EqRef: sp--; s[sp - 1] = s[sp - 1] == s[sp]; break;

            case LoadField: {
                int field = RdU16(code + pc);
                pc += 2;
                const FieldInfo& f = fieldInfo[field];
                if (s[sp - 1] == 0 && classes[f.cls].isValueType) {
                    s[sp - 1] = 0;
                } else {
                    Obj* o = FieldOwner(s[sp - 1], field, fnIndex, start);
                    CHECK();
                    s[sp - 1] = o->fields()[f.slot];
                }
                break;
            }

            case Clone:
                SAFEPOINT();
                s[sp - 1] = CloneValue(s[sp - 1], fnIndex, start);
                CHECK();
                break;

            case CopyInto: {
                SAFEPOINT();
                sp -= 2;
                Obj* dst = Instance(s[sp], fnIndex, start);
                CHECK();
                (void)dst;
                CopyValue(s[sp], s[sp + 1], fnIndex, start);
                CHECK();
                break;
            }

            case MaterializeLocal: {
                SAFEPOINT();
                int local = RdU16(code + pc);
                int cls = RdU16(code + pc + 2);
                pc += 4;
                if (s[base + local] == 0) {
                    int64_t h = NewInstance(cls, fnIndex, start);
                    CHECK();
                    s[base + local] = h;
                }
                s[sp++] = s[base + local];
                break;
            }

            case MaterializeField: {
                SAFEPOINT();
                int field = RdU16(code + pc);
                int cls = RdU16(code + pc + 2);
                pc += 4;
                Obj* owner = FieldOwner(s[sp - 1], field, fnIndex, start);
                CHECK();
                int slot = fieldInfo[field].slot;
                if (owner->fields()[slot] == 0) {
                    int64_t created = NewInstance(cls, fnIndex, start);
                    CHECK();
                    owner->fields()[slot] = created;
                }
                s[sp - 1] = owner->fields()[slot];
                break;
            }

            case MaterializeGlobal: {
                SAFEPOINT();
                int global = RdU16(code + pc);
                int cls = RdU16(code + pc + 2);
                pc += 4;
                if (globals[global] == 0) {
                    int64_t h = NewInstance(cls, fnIndex, start);
                    CHECK();
                    globals[global] = h;
                }
                s[sp++] = globals[global];
                break;
            }

            case MaterializeElement: {
                SAFEPOINT();
                int cls = RdU16(code + pc);
                pc += 2;
                sp--;
                Obj* a = ArrayOf(s[sp - 1], EA_REF, fnIndex, start);
                CHECK();
                int index = I32(s[sp]);
                if (!CheckIndex(a, index, fnIndex, start)) { budget = bud; return false; }
                if (a->data<int64_t>()[index] == 0) {
                    int64_t created = NewInstance(cls, fnIndex, start);
                    CHECK();
                    a->data<int64_t>()[index] = created;
                }
                s[sp - 1] = a->data<int64_t>()[index];
                break;
            }

            case NewCell: {
                SAFEPOINT();
                int access = RdU16(code + pc);
                pc += 2;
                int64_t h = NewPointer(PK_CELL, 0, 0, access, fnIndex, start);
                CHECK();
                s[sp++] = h;
                break;
            }

            case FieldPointer: {
                SAFEPOINT();
                int field = RdU16(code + pc);
                int access = RdU16(code + pc + 2);
                pc += 4;
                int64_t target = s[sp - 1];
                FieldOwner(target, field, fnIndex, start);
                CHECK();
                int64_t h = NewPointer(PK_FIELD, target, fieldInfo[field].slot, access, fnIndex, start);
                CHECK();
                s[sp - 1] = h;
                break;
            }

            case ElementPointer: {
                SAFEPOINT();
                int access = RdU16(code + pc);
                pc += 2;
                sp--;
                int64_t target = s[sp - 1];
                int index = I32(s[sp]);
                Obj* a = ArrayOf(target, access, fnIndex, start);
                CHECK();
                if (!CheckIndex(a, index, fnIndex, start)) { budget = bud; return false; }
                // Like the managed interpreter, an element pointer keeps the default access.
                int64_t h = NewPointer(PK_ELEMENT, target, index, 0, fnIndex, start);
                CHECK();
                s[sp - 1] = h;
                break;
            }

            case GlobalPointer: {
                SAFEPOINT();
                int global = RdU16(code + pc);
                int access = RdU16(code + pc + 2);
                pc += 4;
                int64_t h = NewPointer(PK_GLOBAL, 0, global, access, fnIndex, start);
                CHECK();
                s[sp++] = h;
                break;
            }

            case LoadIndirect: {
                int access = RdU16(code + pc);
                pc += 2;
                Obj* p = Pointer(s[sp - 1], fnIndex, start);
                CHECK();
                int64_t v;
                if (!LoadIndirectAt(p, access, fnIndex, start, &v)) { budget = bud; return false; }
                s[sp - 1] = v;
                break;
            }

            case StoreIndirect: {
                int access = RdU16(code + pc);
                pc += 2;
                sp -= 2;
                Obj* p = Pointer(s[sp], fnIndex, start);
                CHECK();
                if (!StoreIndirectAt(p, s[sp + 1], access, fnIndex, start)) { budget = bud; return false; }
                break;
            }

            case StoreField: {
                int field = RdU16(code + pc);
                pc += 2;
                sp -= 2;
                Obj* o = FieldOwner(s[sp], field, fnIndex, start);
                CHECK();
                o->fields()[fieldInfo[field].slot] = s[sp + 1];
                break;
            }

            case IsInstance: {
                int target = RdU16(code + pc);
                pc += 2;
                if (s[sp - 1] != 0 && !IsInstanceOf(s[sp - 1], target)) s[sp - 1] = 0;
                break;
            }

            case CastClass: {
                int target = RdU16(code + pc);
                pc += 2;
                if (s[sp - 1] != 0 && !IsInstanceOf(s[sp - 1], target)) TRAP(TRAP_CAST, fnIndex, start, target);
                break;
            }

            case NewArray: {
                SAFEPOINT();
                int kind = RdU16(code + pc);
                pc += 2;
                int32_t length = I32(s[sp - 1]);
                if (length < 0) TRAP(TRAP_NEGATIVE_LENGTH, fnIndex, start, length);
                int64_t h = NewArrayOf(kind, length, fnIndex, start);
                CHECK();
                s[sp - 1] = h;
                break;
            }

            case LoadElement: {
                int access = RdU16(code + pc);
                pc += 2;
                sp--;
                Obj* a = ArrayOf(s[sp - 1], access, fnIndex, start);
                CHECK();
                int index = I32(s[sp]);
                if (UNLIKELY(static_cast<uint32_t>(index) >= static_cast<uint32_t>(a->n))) TRAP(TRAP_INDEX, fnIndex, start, index, a->n);
                switch (access) {
                case EA_I8: s[sp - 1] = static_cast<int8_t>(a->data<uint8_t>()[index]); break;
                case EA_U8: s[sp - 1] = a->data<uint8_t>()[index]; break;
                case EA_I16: s[sp - 1] = static_cast<int16_t>(a->data<uint16_t>()[index]); break;
                case EA_U16: s[sp - 1] = a->data<uint16_t>()[index]; break;
                case EA_I32: s[sp - 1] = a->data<int32_t>()[index]; break;
                case EA_F32: s[sp - 1] = EF32(a->data<float>()[index]); break;
                case EA_F64: s[sp - 1] = EF64(a->data<double>()[index]); break;
                default: s[sp - 1] = a->data<int64_t>()[index]; break;
                }
                break;
            }

            case StoreElement: {
                int access = RdU16(code + pc);
                pc += 2;
                sp -= 3;
                Obj* a = ArrayOf(s[sp], access, fnIndex, start);
                CHECK();
                if (!StoreElementAt(a, I32(s[sp + 1]), s[sp + 2], access, fnIndex, start)) { budget = bud; return false; }
                break;
            }

            case ArrayLength: {
                Obj* o = Deref(s[sp - 1], fnIndex, start);
                CHECK();
                if (o->type != OBJ_ARRAY) TRAP(TRAP_NOT_ARRAY, fnIndex, start);
                s[sp - 1] = o->n;
                break;
            }

            case LoadString: s[sp++] = stringHandles[RdU16(code + pc)]; pc += 2; break;

            case StringLength: {
                Obj* o = StringOf(s[sp - 1], fnIndex, start);
                CHECK();
                s[sp - 1] = o->n;
                break;
            }

            case StringCharAt: {
                sp--;
                Obj* o = StringOf(s[sp - 1], fnIndex, start);
                CHECK();
                int index = I32(s[sp]);
                if (static_cast<uint32_t>(index) >= static_cast<uint32_t>(o->n)) TRAP(TRAP_STRING_INDEX, fnIndex, start, index, o->n);
                s[sp - 1] = o->chars()[index];
                break;
            }

            case StringConcat: {
                SAFEPOINT();
                Obj* left = s[sp - 2] == 0 ? nullptr : StringOf(s[sp - 2], fnIndex, start);
                CHECK();
                Obj* right = s[sp - 1] == 0 ? nullptr : StringOf(s[sp - 1], fnIndex, start);
                CHECK();
                int ln = left ? left->n : 0, rn = right ? right->n : 0;
                Obj* result;
                int64_t h = Allocate(OBJ_STRING, 32 + 2LL * (ln + rn), 2 * static_cast<size_t>(ln + rn), fnIndex, start, &result);
                CHECK();
                // The operands stay rooted (stack map) and the heap does not move, so they are still valid.
                result->n = ln + rn;
                if (ln) memcpy(result->chars(), left->chars(), 2 * static_cast<size_t>(ln));
                if (rn) memcpy(result->chars() + ln, right->chars(), 2 * static_cast<size_t>(rn));
                sp--;
                s[sp - 1] = h;
                break;
            }

            case Hash: {
                int type = RdU16(code + pc);
                pc += 2;
                int64_t v = s[sp - 1];
                if (type == T_I32 || type == T_F32) s[sp - 1] = I32(v);
                else if (type == T_I64 || type == T_F64) s[sp - 1] = static_cast<int32_t>(v) ^ static_cast<int32_t>(v >> 32);
                else s[sp - 1] = ReferenceHash(v);
                break;
            }

            case ValueEquals: {
                sp--;
                s[sp - 1] = ReferenceValueEquals(s[sp - 1], s[sp]);
                break;
            }

            case ToText: {
                SAFEPOINT();
                int kind = RdU16(code + pc);
                pc += 2;
                int64_t h = FormatText(kind, s[sp - 1], fnIndex, start);
                CHECK();
                s[sp - 1] = h;
                break;
            }

            case Trap: {
                int64_t message = s[--sp];
                if (message != 0 && Get(message)->type != OBJ_STRING) message = 0;
                TRAP(TRAP_USER, fnIndex, start, message);
            }

            case StringConcatArray: {
                SAFEPOINT();
                Obj* parts = Deref(s[sp - 1], fnIndex, start);
                CHECK();
                if (parts->type != OBJ_ARRAY || parts->kind != AK_REF) TRAP(TRAP_NOT_STRING_ARRAY, fnIndex, start);
                int64_t total = 0;
                for (int i = 0; i < parts->n; i++) {
                    int64_t part = parts->data<int64_t>()[i];
                    if (part != 0) {
                        Obj* str = StringOf(part, fnIndex, start);
                        CHECK();
                        total += str->n;
                    }
                }
                Obj* result;
                int64_t h = Allocate(OBJ_STRING, 32 + 2 * total, 2 * static_cast<size_t>(total), fnIndex, start, &result);
                CHECK();
                result->n = static_cast<int32_t>(total);
                int at = 0;
                for (int i = 0; i < parts->n; i++) {
                    int64_t part = parts->data<int64_t>()[i];
                    if (part != 0) {
                        Obj* str = Get(part);
                        if (str->n) memcpy(result->chars() + at, str->chars(), 2 * static_cast<size_t>(str->n));
                        at += str->n;
                    }
                }
                s[sp - 1] = h;
                break;
            }

            case StringEquals: {
                sp--;
                int64_t a = s[sp - 1], b = s[sp];
                bool equal = a == b;
                if (!equal && a != 0 && b != 0) {
                    Obj* x = StringOf(a, fnIndex, start);
                    CHECK();
                    Obj* y = StringOf(b, fnIndex, start);
                    CHECK();
                    equal = SameChars(x, y);
                }
                s[sp - 1] = equal;
                break;
            }

            case Syscall: {
                SAFEPOINT();
                int index = RdU16(code + pc);
                pc += 2;
                const Import& import = imports[index];
                int argBase = sp - import.paramCount;
                syscallFunction = fnIndex;
                syscallOffset = start;
                int32_t failed = 0;
                int64_t result = g_syscall(user, index, s + argBase, import.paramCount, &failed);
                if (failed) TRAP(TRAP_SYSCALL, fnIndex, start, index);
                sp = argBase;
                if (import.hasResult) s[sp++] = result;
                break;
            }

            case Return: {
                bool hasResult = function->hasResult;
                if (hasResult) s[base] = s[sp - 1];
                int64_t constructed = frameConstructed[frame];
                int returnedBase = base;
                depth--;
                if (depth == entryDepth) {
                    budget = bud;
                    return true;
                }
                frame = depth;
                fnIndex = frameFunction[frame];
                base = frameBase[frame];
                function = &functions[fnIndex];
                code = function->code.data();
                pc = frameResumePc[frame];
                if (constructed != 0) {
                    s[returnedBase] = constructed;
                    sp = returnedBase + 1;
                } else {
                    sp = returnedBase + (hasResult ? 1 : 0);
                }
                break;
            }

            default:
                TRAP(TRAP_INVALID_OPCODE, fnIndex, start, op);
            }
        }
#undef TRAP
#undef CHECK
#undef SAFEPOINT
    }
};

// ---- C ABI ------------------------------------------------------------------------------

ZTX_API int32_t ztx_version() { return 1; }

ZTX_API void ztx_set_callbacks(ZtxSyscallFn syscall, ZtxFormatFn format) {
    g_syscall = syscall;
    g_format = format;
}

ZTX_API ZtxVm* ztx_create(void* user, int32_t functions, int32_t imports, int32_t classes, int32_t fields,
                          int32_t selectors, int32_t strings, int32_t globals) {
    ZtxVm* vm = new ZtxVm();
    vm->user = user;
    vm->functions.resize(functions);
    vm->imports.resize(imports);
    vm->classes.resize(classes);
    vm->fieldInfo.resize(fields);
    vm->selectorParams.resize(selectors);
    vm->literals.resize(strings);
    vm->globalTypes.resize(globals);
    vm->globals.assign(globals, 0);
    vm->stack = static_cast<int64_t*>(calloc(StackSlots, sizeof(int64_t)));
    return vm;
}

ZTX_API void ztx_destroy(ZtxVm* vm) { delete vm; }

// localTypes: all locals, parameters first. Stack maps: mapCount entries of (pc, length) in mapHeads,
// their types concatenated in mapTypes.
ZTX_API void ztx_set_function(ZtxVm* vm, int32_t index, int32_t paramCount, int32_t hasResult, int32_t localCount,
                              const uint8_t* localTypes, const uint8_t* code, int32_t codeLength, int32_t maxStack,
                              int32_t mapCount, const int32_t* mapHeads, const uint8_t* mapTypes) {
    Function& f = vm->functions[index];
    f.paramCount = paramCount;
    f.hasResult = hasResult != 0;
    f.localCount = localCount;
    f.localTypes.assign(localTypes, localTypes + localCount);
    f.code.assign(code, code + codeLength);
    f.code.resize(codeLength + 16, 0); // padding so operand reads never run past the end
    f.maxStack = maxStack;
    f.mapAt.assign(codeLength + 1, -1);
    f.maps.resize(mapCount);
    const uint8_t* types = mapTypes;
    for (int i = 0; i < mapCount; i++) {
        int pc = mapHeads[2 * i], length = mapHeads[2 * i + 1];
        f.maps[i].assign(types, types + length);
        types += length;
        if (pc >= 0 && pc <= codeLength) f.mapAt[pc] = i;
    }
}

ZTX_API void ztx_set_import(ZtxVm* vm, int32_t index, int32_t paramCount, int32_t hasResult) {
    vm->imports[index].paramCount = paramCount;
    vm->imports[index].hasResult = hasResult != 0;
}

ZTX_API void ztx_set_class(ZtxVm* vm, int32_t index, int32_t baseClass, int32_t isValueType, int32_t fieldCount,
                           const uint8_t* fieldTypes, const uint8_t* valueFields, int32_t interfaceCount,
                           const int32_t* interfaces, int32_t methodCount, const int32_t* methods) {
    Class& c = vm->classes[index];
    c.base = baseClass;
    c.isValueType = isValueType != 0;
    c.fieldTypes.assign(fieldTypes, fieldTypes + fieldCount);
    c.valueField.assign(valueFields, valueFields + fieldCount);
    c.interfaces.assign(interfaces, interfaces + interfaceCount);
    c.methods.clear();
    for (int i = 0; i < methodCount; i++) c.methods.emplace_back(methods[2 * i], methods[2 * i + 1]);
    std::sort(c.methods.begin(), c.methods.end());
}

ZTX_API void ztx_set_field(ZtxVm* vm, int32_t index, int32_t cls, int32_t slot) {
    vm->fieldInfo[index].cls = cls;
    vm->fieldInfo[index].slot = slot;
}

ZTX_API void ztx_set_selector(ZtxVm* vm, int32_t index, int32_t paramCount) { vm->selectorParams[index] = paramCount; }

ZTX_API void ztx_set_string(ZtxVm* vm, int32_t index, const char16_t* chars, int32_t length) {
    vm->literals[index].assign(chars, chars + length);
}

ZTX_API void ztx_set_global(ZtxVm* vm, int32_t index, int32_t type) { vm->globalTypes[index] = static_cast<uint8_t>(type); }

// Builds assignability (bases precede derived classes) and allocates the string literals.
ZTX_API void ztx_finish(ZtxVm* vm) {
    size_t words = (vm->classes.size() + 63) / 64;
    for (size_t i = 0; i < vm->classes.size(); i++) {
        Class& c = vm->classes[i];
        c.assignable.assign(words ? words : 1, 0);
        c.assignable[i >> 6] |= 1ull << (i & 63);
        if (c.base != 0xFFFF) {
            const Class& b = vm->classes[c.base];
            for (size_t w = 0; w < words; w++) c.assignable[w] |= b.assignable[w];
        }
        for (int32_t iface : c.interfaces) c.assignable[iface >> 6] |= 1ull << (iface & 63);
    }
    for (auto& literal : vm->literals) {
        Obj* obj = static_cast<Obj*>(calloc(1, sizeof(Obj) + 2 * literal.size()));
        obj->type = OBJ_STRING;
        obj->n = static_cast<int32_t>(literal.size());
        obj->size = 32 + 2LL * static_cast<int64_t>(literal.size());
        if (!literal.empty()) memcpy(obj->chars(), literal.data(), 2 * literal.size());
        vm->stringHandles.push_back(vm->Add(obj));
    }
}

// Returns 0 on success, 1 on a trap (details in *trap), 2 if code is already running.
ZTX_API int32_t ztx_invoke(ZtxVm* vm, int32_t function, const int64_t* args, int32_t argCount, int64_t budget,
                           int64_t* result, ZtxTrap* trap) {
    if (vm->depth != 0) return 2;
    vm->trap = {};
    vm->budget = budget;
    if (argCount) memcpy(vm->stack, args, 8 * static_cast<size_t>(argCount));
    bool ok = vm->Execute(function);
    vm->lastInstructions = budget - vm->budget;
    vm->depth = 0;
    vm->temporaryRoots.clear();
    if (!ok) {
        *trap = vm->trap;
        return 1;
    }
    *result = vm->functions[function].hasResult ? vm->stack[0] : 0;
    return 0;
}

ZTX_API int64_t ztx_last_instructions(ZtxVm* vm) { return vm->lastInstructions; }
ZTX_API int32_t ztx_heap_objects(ZtxVm* vm) { return static_cast<int32_t>(vm->objects.size() - vm->freeList.size()); }
ZTX_API int64_t ztx_heap_bytes(ZtxVm* vm) { return vm->liveBytes; }
ZTX_API int32_t ztx_collections(ZtxVm* vm) { return vm->collections; }
ZTX_API int32_t ztx_depth(ZtxVm* vm) { return vm->depth; }
ZTX_API void ztx_collect(ZtxVm* vm) { vm->Collect(); }

ZTX_API void ztx_syscall_site(ZtxVm* vm, int32_t* function, int32_t* offset) {
    *function = vm->syscallFunction;
    *offset = vm->syscallOffset;
}

// Object kind of a non-null handle: 1 instance, 2 array (kind in *detail), 3 pointer, 4 string; *length set.
ZTX_API int32_t ztx_object_info(ZtxVm* vm, int64_t handle, int32_t* detail, int32_t* length) {
    Obj* o = vm->Get(handle);
    *detail = o->kind;
    *length = o->n;
    return o->type;
}

// Copies a string's code units or an array's raw elements.
ZTX_API void ztx_object_copy(ZtxVm* vm, int64_t handle, void* destination) {
    Obj* o = vm->Get(handle);
    size_t bytes = o->type == OBJ_STRING ? 2 * static_cast<size_t>(o->n)
                                         : static_cast<size_t>(o->n) * ZtxVm::ElementSize(o->kind);
    if (bytes) memcpy(destination, o + 1, bytes);
}

// Allocates a string (kind 0) or an array of the given kind with copied contents. Returns the handle, or 0 when
// the heap limit is reached.
ZTX_API int64_t ztx_new_object(ZtxVm* vm, int32_t kind, const void* data, int32_t length) {
    vm->trap = {};
    int64_t h;
    if (kind == 0) {
        h = vm->NewString(static_cast<const char16_t*>(data), length, vm->syscallFunction, vm->syscallOffset);
    } else {
        h = vm->NewArrayOf(kind, length, vm->syscallFunction, vm->syscallOffset);
        if (h && length) memcpy(vm->Get(h) + 1, data, static_cast<size_t>(length) * ZtxVm::ElementSize(kind));
    }
    vm->trap = {};
    return h;
}
