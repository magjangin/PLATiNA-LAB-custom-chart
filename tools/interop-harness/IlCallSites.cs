using System.Reflection;
using System.Reflection.Emit;

/// <summary>
/// 메서드 하나의 IL을 앞에서부터 훑으며 스택을 흉내 내, call/callvirt 호출부의 인자(문자열 상수·정적 타입·자기 인자 번호)를 뽑는다.
/// 분기 대상에는 스택 사본을 남긴다. C# 컴파일러 출력(전방 분기, 삼항·?? 연산자)에 충분한 근사이며 완전한 데이터 흐름 분석은 아니다.
/// </summary>
sealed class IlCallSites
{
    public sealed class Slot
    {
        public string Literal;
        public Type Type;
        public int Arg = -1;
        public Slot Copy() => (Slot)MemberwiseClone();
    }

    static readonly Dictionary<short, OpCode> Ops =
        typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value);

    readonly MethodBase _method;
    readonly MethodBody _body;
    readonly byte[] _il;
    readonly Type[] _typeArgs, _methodArgs;
    readonly Dictionary<int, List<Slot>> _snapshots = new();
    readonly List<(MethodBase callee, Slot[] args)> _calls = new();
    List<Slot> _stack = new();

    // 지금 보고 있는 명령
    OpCode _op;
    int _operand, _next;

    public static List<(MethodBase callee, Slot[] args)> Of(MethodBase method)
    {
        var body = method.GetMethodBody();
        byte[] il;
        try { il = body?.GetILAsByteArray(); } catch { il = null; }
        return il == null ? new() : new IlCallSites(method, body, il).Walk();
    }

    IlCallSites(MethodBase method, MethodBody body, byte[] il)
    {
        _method = method;
        _body = body;
        _il = il;
        _typeArgs = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
        _methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
        foreach (var c in body.ExceptionHandlingClauses)
        {
            _snapshots[c.HandlerOffset] = c.Flags == ExceptionHandlingClauseOptions.Clause ? new List<Slot> { new() { Type = c.CatchType } } : new List<Slot>();
            if (c.Flags == ExceptionHandlingClauseOptions.Filter) _snapshots[c.FilterOffset] = new List<Slot> { new() };
        }
    }

    List<(MethodBase callee, Slot[] args)> Walk()
    {
        bool fellThrough = true;
        for (int i = 0; i < _il.Length; i = _next)
        {
            if (_snapshots.TryGetValue(i, out var snapshot) && (!fellThrough || _stack.Count == 0)) _stack = Copy(snapshot);
            else if (!fellThrough) _stack.Clear();

            if (!Decode(i)) break;
            fellThrough = Step();
        }
        return _calls;
    }

    bool Decode(int at)
    {
        short value = _il[at] == 0xFE && at + 1 < _il.Length ? (short)(0xFE00 | _il[at + 1]) : _il[at];
        if (!Ops.TryGetValue(value, out _op)) return false;
        _operand = at + _op.Size;
        _next = _operand + _op.OperandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + Int() * 4,
            _ => 4,
        };
        return true;
    }

    /// <returns>다음 명령으로 그대로 이어지는지</returns>
    bool Step()
    {
        if (_op == OpCodes.Ldstr) PushString();
        else if (IsLoad("ldarg")) PushArgument(VariableIndex());
        else if (IsLoad("ldloc")) PushLocal(VariableIndex());
        else if (_op == OpCodes.Ldfld || _op == OpCodes.Ldsfld)
        {
            if (_op == OpCodes.Ldfld) Pop();
            Push((Resolve() as FieldInfo)?.FieldType);
        }
        else if (_op == OpCodes.Call || _op == OpCodes.Callvirt || _op == OpCodes.Newobj) Call();
        else if (_op == OpCodes.Dup) _stack.Add(_stack.Count > 0 ? _stack[^1].Copy() : new Slot());
        else if (_op == OpCodes.Castclass || _op == OpCodes.Isinst || _op == OpCodes.Box || _op == OpCodes.Unbox_Any)
        {
            Pop();
            Push(Resolve() as Type);
        }
        else if (_op == OpCodes.Leave || _op == OpCodes.Leave_S)
        {
            Branch(_next + (_op == OpCodes.Leave_S ? (sbyte)_il[_operand] : Int()));
            return End();
        }
        else if (_op == OpCodes.Ret || _op == OpCodes.Throw || _op == OpCodes.Rethrow || _op == OpCodes.Endfinally) return End();
        else
        {
            StepOther();
            if (_op.FlowControl == FlowControl.Branch) return End();
        }
        return true;
    }

    bool End()
    {
        _stack.Clear();
        return false;
    }

    /// <summary>내용을 따라가지 않는 명령: 꺼내고 넣는 개수만 맞추고 분기 대상에 스택 사본을 남긴다.</summary>
    void StepOther()
    {
        int pops = _op.StackBehaviourPop switch
        {
            StackBehaviour.Pop0 or StackBehaviour.Varpop => 0,
            StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
            StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8
                or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref
                or StackBehaviour.Popref_popi_pop1 => 3,
            _ => 2,
        };
        for (int k = 0; k < pops; k++) Pop();

        if (_op.OperandType == OperandType.ShortInlineBrTarget) Branch(_next + (sbyte)_il[_operand]);
        else if (_op.OperandType == OperandType.InlineBrTarget) Branch(_next + Int());
        else if (_op.OperandType == OperandType.InlineSwitch)
            for (int k = 1; k <= Int(); k++) Branch(_next + BitConverter.ToInt32(_il, _operand + k * 4));

        int pushes = _op.StackBehaviourPush switch
        {
            StackBehaviour.Push0 or StackBehaviour.Varpush => 0,
            StackBehaviour.Push1_push1 => 2,
            _ => 1,
        };
        for (int k = 0; k < pushes; k++) _stack.Add(new Slot());
    }

    void Call()
    {
        if (Resolve() is not MethodBase callee) { _stack.Clear(); return; }

        bool creates = _op == OpCodes.Newobj;
        var args = new Slot[callee.GetParameters().Length + (callee.IsStatic || creates ? 0 : 1)];
        for (int k = args.Length - 1; k >= 0; k--) args[k] = Pop();
        if (!creates) _calls.Add((callee, args));

        if (creates) Push(callee.DeclaringType);
        else if (callee is MethodInfo mi && mi.ReturnType != typeof(void)) Push(mi.ReturnType);
    }

    void PushString()
    {
        string literal = null;
        try { literal = _method.Module.ResolveString(Int()); } catch { }
        _stack.Add(new Slot { Literal = literal, Type = typeof(string) });
    }

    void PushArgument(int index)
    {
        int parameter = _method.IsStatic ? index : index - 1;
        var ps = _method.GetParameters();
        var type = parameter == -1 && index == 0 ? _method.DeclaringType : parameter >= 0 && parameter < ps.Length ? ps[parameter].ParameterType : null;
        _stack.Add(new Slot { Arg = index, Type = type });
    }

    void PushLocal(int index) => Push(index >= 0 && index < _body.LocalVariables.Count ? _body.LocalVariables[index].LocalType : null);

    void Push(Type type) => _stack.Add(new Slot { Type = type });

    Slot Pop()
    {
        if (_stack.Count == 0) return new Slot();
        var top = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        return top;
    }

    void Branch(int target)
    {
        if (!_snapshots.ContainsKey(target)) _snapshots[target] = Copy(_stack);
    }

    static List<Slot> Copy(List<Slot> stack) => stack.Select(s => s.Copy()).ToList();

    /// <summary>ldarg.0·ldarg.s처럼 값을 올리는 명령(주소를 올리는 ldarga 등은 빼고).</summary>
    bool IsLoad(string name) => _op.Name.StartsWith(name, StringComparison.Ordinal) && !_op.Name.StartsWith(name + "a", StringComparison.Ordinal);

    int VariableIndex() => _op.OperandType switch
    {
        OperandType.InlineNone => _op.Name[^1] - '0',
        OperandType.ShortInlineVar => _il[_operand],
        OperandType.InlineVar => BitConverter.ToUInt16(_il, _operand),
        _ => -1,
    };

    int Int() => BitConverter.ToInt32(_il, _operand);

    MemberInfo Resolve()
    {
        try { return _method.Module.ResolveMember(Int(), _typeArgs, _methodArgs); } catch { return null; }
    }
}
