using System.Globalization;

namespace RodMachado.Abl;

public enum ValueKind { Number, String, Object }

/// <summary>An ABL value: a number (booleans are 0/1), a string, or a host object / array.</summary>
public readonly record struct AblValue(ValueKind Kind, double Number, string? Text, object? Object)
{
    public static readonly AblValue Zero = new(ValueKind.Number, 0, null, null);
    public static readonly AblValue True = new(ValueKind.Number, 1, null, null);
    public static AblValue Of(double n) => new(ValueKind.Number, n, null, null);
    public static AblValue Of(bool b) => b ? True : Zero;
    public static AblValue Of(string s) => new(ValueKind.String, 0, s, null);
    public static AblValue OfObject(object? o) => new(ValueKind.Object, 0, null, o);

    public bool IsTrue => Kind switch
    {
        ValueKind.Number => Number != 0,
        ValueKind.String => !string.IsNullOrEmpty(Text),
        _ => Object is not null,
    };

    public double AsNumber => Kind switch
    {
        ValueKind.Number => Number,
        ValueKind.String => double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0,
        _ => Object is null ? 0 : 1,
    };

    public string AsString => Kind switch
    {
        ValueKind.String => Text ?? "",
        ValueKind.Number => FormatNumber(Number),
        _ => Object?.ToString() ?? "",
    };

    /// <summary>Integers without decimals, other values with up to 2 decimals (as the FSX messages show them).</summary>
    public static string FormatNumber(double n)
    {
        if (Math.Abs(n - Math.Round(n)) < 1e-9) return Math.Round(n).ToString("0", CultureInfo.InvariantCulture);
        return n.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public override string ToString() => AsString;
}

/// <summary>A script-visible host object (aircraft, autopilot, radio...). Member names are case-insensitive.</summary>
public interface IAblObject
{
    AblValue Get(string member);
    void Set(string member, AblValue value);
    AblValue Call(string method, IReadOnlyList<AblValue> args);
}

/// <summary>Built-in functions (getShell, getWorld, Print...) and the script output.</summary>
public interface IAblHost
{
    bool TryCallBuiltin(string name, IReadOnlyList<AblValue> args, out AblValue result);
    void Print(string text);
}

/// <summary>Fixed-size, possibly multi-dimensional array (Number[4,2], String[50], Engine[4]...).</summary>
public sealed class AblArray(int[] dimensions, AblValue initial)
{
    private readonly AblValue[] _items = Enumerable.Repeat(initial, dimensions.Aggregate(1, (a, b) => a * Math.Max(b, 1))).ToArray();
    public int[] Dimensions { get; } = dimensions;

    public int Offset(IReadOnlyList<int> index)
    {
        if (index.Count != Dimensions.Length) throw new AblException($"array has {Dimensions.Length} dimensions, {index.Count} indexes given");
        var offset = 0;
        for (var i = 0; i < index.Count; i++)
        {
            if (index[i] < 0 || index[i] >= Dimensions[i]) throw new AblException($"array index {index[i]} out of range 0..{Dimensions[i] - 1}");
            offset = offset * Dimensions[i] + index[i];
        }
        return offset;
    }

    public AblValue this[IReadOnlyList<int> index]
    {
        get => _items[Offset(index)];
        set => _items[Offset(index)] = value;
    }
}

public sealed class AblRuntimeException(string message) : Exception(message);

/// <summary>
/// Tree-walking interpreter for one lesson module. The host calls <see cref="Start"/> once (runs the
/// script's Init function), then <see cref="RunFrame"/> at every simulator frame (the module code),
/// and <see cref="CallEvent"/> for asynchronous events (OnStall, onUserEvent1/2, on_Crash).
/// Non-static module variables are reset at every frame; static ones keep their value.
/// </summary>
public sealed class Interpreter
{
    private sealed class Slot(AblValue value) { public AblValue Value = value; }
    private enum Flow { Normal, Return }

    private readonly ModuleDecl _module;
    private readonly IAblHost _host;
    private readonly Dictionary<string, AblValue> _constants = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Slot> _globals = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(VarDecl Decl, Slot Slot)> _nonStatic = [];
    private readonly Dictionary<string, FunctionDecl> _functions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<Dictionary<string, Slot>> _frames = new();
    private AblValue _returnValue;
    private int _depth;

    public Interpreter(ModuleDecl module, IAblHost host)
    {
        _module = module;
        _host = host;
        _constants["TRUE"] = AblValue.True;
        _constants["FALSE"] = AblValue.Zero;
        _constants["NULL"] = AblValue.OfObject(null);
        foreach (var c in module.Constants) _constants[c.Name] = Eval(c.Value);
        foreach (var f in module.Functions) _functions[f.Name] = f;
        foreach (var v in module.Variables)
        {
            var slot = new Slot(DefaultValue(v));
            _globals[v.Name] = slot;
            if (!v.IsStatic) _nonStatic.Add((v, slot));
        }
    }

    public string ModuleName => _module.Name;
    public long Statements { get; private set; }

    public bool HasFunction(string name) => _functions.ContainsKey(name);

    /// <summary>Module constants (name, value), in declaration order.</summary>
    public IEnumerable<(string Name, AblValue Value)> Constants =>
        _module.Constants.Select(c => (c.Name, _constants[c.Name]));

    /// <summary>Reads a module variable or constant (for logs and tests).</summary>
    /// <summary>A variable whose every assignment is reported to <see cref="Watch"/> (the lesson state, nState).</summary>
    public string? WatchedName { get; set; }
    public Action<AblValue>? Watch { get; set; }

    public AblValue? Read(string name) =>
        _globals.TryGetValue(name, out var s) ? s.Value : _constants.TryGetValue(name, out var c) ? c : null;

    public void Write(string name, AblValue value)
    {
        if (!_globals.TryGetValue(name, out var s)) throw new AblRuntimeException($"no variable {name}");
        s.Value = value;
    }

    public void Start()
    {
        if (HasFunction("Init")) CallFunction(_functions["Init"], [], _module.Functions[0].At);
    }

    public void RunFrame()
    {
        foreach (var (decl, slot) in _nonStatic) slot.Value = DefaultValue(decl);
        _frames.Clear();
        _frames.Push(new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase));
        try { ExecBlock(_module.Body); }
        finally { _frames.Clear(); }
    }

    /// <summary>Calls an event handler if the script defines it; returns false otherwise.</summary>
    public bool CallEvent(string name)
    {
        if (!_functions.TryGetValue(name, out var f)) return false;
        CallFunction(f, [], f.At);
        return true;
    }

    // ------------------------------------------------------------------ declarations

    private AblValue DefaultValue(VarDecl v)
    {
        var scalar = v.Type.ToLowerInvariant() switch
        {
            "number" or "integer" or "real" or "boolean" or "char" => AblValue.Zero,
            "string" => AblValue.Of(""),
            _ => AblValue.OfObject(null),
        };
        if (v.Dimensions.Count == 0) return scalar;
        var dims = v.Dimensions.Select(d => (int)Eval(d).AsNumber).ToArray();
        return AblValue.OfObject(new AblArray(dims, scalar));
    }

    // ------------------------------------------------------------------ statements

    private Flow ExecBlock(IReadOnlyList<Stmt> block)
    {
        foreach (var s in block)
            if (Exec(s) == Flow.Return) return Flow.Return;
        return Flow.Normal;
    }

    private Flow Exec(Stmt s)
    {
        Statements++;
        switch (s)
        {
            case AssignStmt a:
                Assign(a.Target, Eval(a.Value));
                return Flow.Normal;
            case ExprStmt e:
                Eval(e.Expr, statement: true);
                return Flow.Normal;
            case IfStmt i:
                return ExecBlock(Eval(i.Condition).IsTrue ? i.Then : i.Else);
            case SwitchStmt sw:
            {
                var value = Eval(sw.Value);
                foreach (var c in sw.Cases)
                    if (AreEqual(value, Eval(c.Label)))
                        return ExecBlock(c.Body);
                return Flow.Normal;
            }
            case ForStmt f:
            {
                var from = Eval(f.From).AsNumber;
                var to = Eval(f.To).AsNumber;
                for (var x = from; x <= to; x++)
                {
                    Assign(f.Variable, AblValue.Of(x));
                    if (ExecBlock(f.Body) == Flow.Return) return Flow.Return;
                }
                return Flow.Normal;
            }
            case WhileStmt w:
            {
                var guard = 0;
                while (Eval(w.Condition).IsTrue)
                {
                    if (++guard > 100_000) throw Error(w.At, "endless while loop");
                    if (ExecBlock(w.Body) == Flow.Return) return Flow.Return;
                }
                return Flow.Normal;
            }
            case ReturnStmt r:
                _returnValue = r.Value is null ? AblValue.Zero : Eval(r.Value);
                return Flow.Return;
            default:
                throw Error(s.At, "unknown statement");
        }
    }

    // ------------------------------------------------------------------ variables

    private Slot? FindSlot(string name)
    {
        if (_frames.Count > 0 && _frames.Peek().TryGetValue(name, out var local)) return local;
        return _globals.TryGetValue(name, out var global) ? global : null;
    }

    private void Assign(Expr target, AblValue value)
    {
        switch (target)
        {
            case NameExpr n:
                if (FindSlot(n.Name) is { } slot)
                {
                    slot.Value = Coerce(slot.Value, value);
                    if (Watch is { } watch && n.Name.Equals(WatchedName, StringComparison.OrdinalIgnoreCase)) watch(slot.Value);
                    return;
                }
                if (_constants.ContainsKey(n.Name)) throw Error(n.At, $"assignment to constant {n.Name}");
                // ABL is loosely typed: an undeclared name becomes a module variable
                _globals[n.Name] = new Slot(value);
                return;
            case IndexExpr ix:
            {
                var array = Eval(ix.Target).Object as AblArray ?? throw Error(ix.At, "not an array");
                var index = Indexes(ix);
                array[index] = Coerce(array[index], value);
                return;
            }
            case MemberExpr m when m.Args is null:
            {
                var obj = Eval(m.Target).Object as IAblObject ?? throw Error(m.At, $"{Describe(m.Target)} is not an object (member {m.Member})");
                obj.Set(m.Member, value);
                return;
            }
            default:
                throw Error(target.At, "cannot assign to this expression");
        }
    }

    /// <summary>A String variable keeps holding text even when a number is assigned to it, and vice versa.</summary>
    private static AblValue Coerce(AblValue current, AblValue value) => current.Kind switch
    {
        ValueKind.String when value.Kind == ValueKind.Number => AblValue.Of(value.AsString),
        ValueKind.Number when value.Kind == ValueKind.String => AblValue.Of(value.AsNumber),
        _ => value,
    };

    private int[] Indexes(IndexExpr ix) => ix.Indexes.Select(e => (int)Math.Round(Eval(e).AsNumber)).ToArray();

    // ------------------------------------------------------------------ expressions

    private AblValue Eval(Expr e, bool statement = false)
    {
        switch (e)
        {
            case NumberLit n: return AblValue.Of(n.Value);
            case StringLit s: return AblValue.Of(s.Value);
            case NameExpr n:
            {
                if (FindSlot(n.Name) is { } slot) return slot.Value;
                if (_constants.TryGetValue(n.Name, out var c)) return c;
                if (_functions.TryGetValue(n.Name, out var f)) return CallFunction(f, [], n.At);
                if (_host.TryCallBuiltin(n.Name, [], out var r)) return r;
                throw Error(n.At, $"unknown name {n.Name}");
            }
            case CallExpr call: return Call(call);
            case IndexExpr ix:
            {
                var array = Eval(ix.Target).Object as AblArray ?? throw Error(ix.At, $"{Describe(ix.Target)} is not an array");
                return array[Indexes(ix)];
            }
            case MemberExpr m:
            {
                var target = Eval(m.Target);
                var obj = target.Object as IAblObject ?? throw Error(m.At, $"{Describe(m.Target)} is not an object (member {m.Member})");
                if (m.Args is not null) return obj.Call(m.Member, m.Args.Select(a => Eval(a)).ToList());
                // "S.AdvanceSoundQueue;" as a statement is a method call without arguments
                return statement ? obj.Call(m.Member, []) : obj.Get(m.Member);
            }
            case UnaryExpr u:
            {
                var v = Eval(u.Operand);
                return u.Op switch
                {
                    "-" => AblValue.Of(-v.AsNumber),
                    "+" => AblValue.Of(v.AsNumber),
                    "not" => AblValue.Of(!v.IsTrue),
                    _ => throw Error(u.At, $"unknown operator {u.Op}"),
                };
            }
            case BinaryExpr b:
            {
                var l = Eval(b.Left);
                var r = Eval(b.Right);
                return b.Op switch
                {
                    "+" when l.Kind == ValueKind.String || r.Kind == ValueKind.String => AblValue.Of(l.AsString + r.AsString),
                    "+" => AblValue.Of(l.AsNumber + r.AsNumber),
                    "-" => AblValue.Of(l.AsNumber - r.AsNumber),
                    "*" => AblValue.Of(l.AsNumber * r.AsNumber),
                    "/" => AblValue.Of(r.AsNumber == 0 ? 0 : l.AsNumber / r.AsNumber),
                    "div" => AblValue.Of(r.AsNumber == 0 ? 0 : Math.Truncate(l.AsNumber / r.AsNumber)),
                    "mod" => AblValue.Of(r.AsNumber == 0 ? 0 : l.AsNumber % r.AsNumber),
                    "and" => AblValue.Of(l.IsTrue && r.IsTrue),
                    "or" => AblValue.Of(l.IsTrue || r.IsTrue),
                    "==" => AblValue.Of(AreEqual(l, r)),
                    "<>" => AblValue.Of(!AreEqual(l, r)),
                    "<" => AblValue.Of(Compare(l, r) < 0),
                    ">" => AblValue.Of(Compare(l, r) > 0),
                    "<=" => AblValue.Of(Compare(l, r) <= 0),
                    ">=" => AblValue.Of(Compare(l, r) >= 0),
                    _ => throw Error(b.At, $"unknown operator {b.Op}"),
                };
            }
            default:
                throw Error(e.At, "unknown expression");
        }
    }

    private static bool AreEqual(AblValue a, AblValue b)
    {
        if (a.Kind == ValueKind.String && b.Kind == ValueKind.String) return string.Equals(a.Text, b.Text, StringComparison.Ordinal);
        if (a.Kind == ValueKind.Object || b.Kind == ValueKind.Object) return ReferenceEquals(a.Object, b.Object);
        return Math.Abs(a.AsNumber - b.AsNumber) < 1e-9;
    }

    private static int Compare(AblValue a, AblValue b) =>
        a.Kind == ValueKind.String && b.Kind == ValueKind.String
            ? string.CompareOrdinal(a.Text, b.Text)
            : a.AsNumber.CompareTo(b.AsNumber);

    private AblValue Call(CallExpr call)
    {
        if (_functions.TryGetValue(call.Name, out var f))
            return CallFunction(f, call.Args.Select(a => Eval(a)).ToList(), call.At);
        if (string.Equals(call.Name, "concat", StringComparison.OrdinalIgnoreCase))
        {
            // concat(target, value): appends to a string variable or array element (by reference)
            if (call.Args.Count != 2) throw Error(call.At, "concat needs 2 arguments");
            var current = Eval(call.Args[0]).AsString;
            Assign(call.Args[0], AblValue.Of(current + Eval(call.Args[1]).AsString));
            return AblValue.Zero;
        }
        var args = call.Args.Select(a => Eval(a)).ToList();
        if (_host.TryCallBuiltin(call.Name, args, out var result)) return result;
        throw Error(call.At, $"unknown function {call.Name}");
    }

    private AblValue CallFunction(FunctionDecl f, IReadOnlyList<AblValue> args, Token at)
    {
        if (++_depth > 200) { _depth = 0; throw Error(at, "call stack too deep"); }
        try
        {
            var locals = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < f.Params.Count; i++)
            {
                var declared = DefaultValue(new VarDecl(at, f.Params[i].Name, f.Params[i].Type, [], false));
                var value = i < args.Count ? args[i] : declared;
                locals[f.Params[i].Name] = new Slot(Coerce(declared, value));
            }
            foreach (var v in f.Locals) locals[v.Name] = new Slot(DefaultValue(v));
            _frames.Push(locals);
            _returnValue = AblValue.Zero;
            try
            {
                return ExecBlock(f.Body) == Flow.Return ? _returnValue : AblValue.Zero;
            }
            finally { _frames.Pop(); }
        }
        finally { _depth--; }
    }

    private static string Describe(Expr e) => e switch
    {
        NameExpr n => n.Name,
        MemberExpr m => $"{Describe(m.Target)}.{m.Member}",
        IndexExpr i => $"{Describe(i.Target)}[]",
        CallExpr c => $"{c.Name}()",
        _ => "expression",
    };

    private static AblRuntimeException Error(Token at, string message) => new($"{at.File}:{at.Line}: {message}");
}
