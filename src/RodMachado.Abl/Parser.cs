namespace RodMachado.Abl;

/// <summary>
/// Recursive-descent parser for the ABLScript dialect of the FSX lessons. Keywords and names are
/// case-insensitive. Operator precedence is Pascal-like, as in the original ABL
/// (relational &lt; additive/or &lt; multiplicative/and &lt; unary/not).
/// </summary>
public sealed class Parser
{
    private static readonly HashSet<string> BlockEnds = new(StringComparer.OrdinalIgnoreCase)
    {
        "endif", "else", "endfor", "endwhile", "endcase", "endswitch", "endfunction", "endmodule", "case",
    };

    private readonly List<Token> _t;
    private int _p;

    private Parser(List<Token> tokens) => _t = tokens;

    public static ModuleDecl ParseModule(string text, string file, IIncludeResolver? includes) =>
        new Parser(Lexer.Tokenize(text, file, includes)).Module();

    private Token Peek(int ahead = 0) => _t[Math.Min(_p + ahead, _t.Count - 1)];
    private Token Next() => _t[Math.Min(_p++, _t.Count - 1)];
    private bool At(string text) => Peek().Is(text);
    private bool Accept(string text)
    {
        if (!At(text)) return false;
        _p++;
        return true;
    }
    private Token Expect(string text) =>
        At(text) ? Next() : throw Error($"expected '{text}'");
    private Token ExpectIdentifier() =>
        Peek().Kind == TokenKind.Identifier ? Next() : throw Error("expected a name");
    private AblException Error(string message) => new($"{Peek().File}:{Peek().Line}: {message}, found {Peek()}");
    private void SkipSemicolons() { while (Accept(";")) { } }

    // ------------------------------------------------------------------ module

    private ModuleDecl Module()
    {
        SkipSemicolons();
        Expect("module");
        var name = ExpectIdentifier().Text;
        SkipSemicolons();
        var constants = new List<ConstDecl>();
        var variables = new List<VarDecl>();
        var functions = new List<FunctionDecl>();
        List<Stmt> body = [];
        while (true)
        {
            SkipSemicolons();
            if (Accept("const"))
            {
                while (Peek().Kind == TokenKind.Identifier && !IsSectionKeyword(Peek()))
                {
                    var at = Next();
                    Expect("=");
                    constants.Add(new ConstDecl(at, at.Text, Expression()));
                    SkipSemicolons();
                }
            }
            else if (Accept("var"))
            {
                while (true)
                {
                    SkipSemicolons();
                    if (At("function")) functions.Add(Function());
                    else if (Peek().Kind == TokenKind.Identifier && !IsSectionKeyword(Peek())) variables.AddRange(Declaration());
                    else break;
                }
            }
            else if (At("function")) functions.Add(Function());
            else if (Accept("code"))
            {
                body = Block();
                Expect("endmodule");
                Accept(".");
                break;
            }
            else throw Error("expected const, var, function or code");
        }
        return new ModuleDecl(name, constants, variables, functions, body);
    }

    private static bool IsSectionKeyword(Token t) =>
        t.Is("const") || t.Is("var") || t.Is("code") || t.Is("function") || t.Is("endmodule");

    private List<VarDecl> Declaration()
    {
        var isStatic = Accept("static");
        var type = ExpectIdentifier();
        var dims = new List<Expr>();
        if (Accept("["))
        {
            do dims.Add(Expression()); while (Accept(","));
            Expect("]");
        }
        var result = new List<VarDecl>();
        do
        {
            var name = ExpectIdentifier();
            result.Add(new VarDecl(name, name.Text, type.Text, dims, isStatic));
        } while (Accept(","));
        SkipSemicolons();
        return result;
    }

    private FunctionDecl Function()
    {
        Expect("function");
        var name = ExpectIdentifier();
        var parameters = new List<Param>();
        if (Accept("("))
        {
            while (!At(")"))
            {
                var type = ExpectIdentifier().Text;
                var pname = ExpectIdentifier().Text;
                parameters.Add(new Param(pname, type));
                if (!Accept(",")) Accept(";");
            }
            Expect(")");
        }
        string? returnType = null;
        if (Accept(":")) returnType = ExpectIdentifier().Text;
        SkipSemicolons();
        var locals = new List<VarDecl>();
        if (Accept("var"))
            while (!At("code"))
            {
                SkipSemicolons();
                if (At("code")) break;
                locals.AddRange(Declaration());
            }
        Expect("code");
        var body = Block();
        Expect("endfunction");
        SkipSemicolons();
        return new FunctionDecl(name, name.Text, parameters, returnType, locals, body);
    }

    // ------------------------------------------------------------------ statements

    private List<Stmt> Block()
    {
        var list = new List<Stmt>();
        while (true)
        {
            SkipSemicolons();
            if (Peek().Kind == TokenKind.End || (Peek().Kind == TokenKind.Identifier && BlockEnds.Contains(Peek().Text))) return list;
            list.Add(Statement());
        }
    }

    private Stmt Statement()
    {
        var at = Peek();
        if (Accept("if"))
        {
            var cond = Expression();
            Expect("then");
            var then = Block();
            List<Stmt> otherwise = [];
            if (Accept("else")) otherwise = Block();
            Expect("endif");
            return new IfStmt(at, cond, then, otherwise);
        }
        if (Accept("switch"))
        {
            var value = Expression();
            var cases = new List<CaseClause>();
            SkipSemicolons();
            while (Accept("case"))
            {
                var caseAt = _t[_p - 1];
                var label = Expression();
                Expect(":");
                var body = Block();
                Expect("endcase");
                cases.Add(new CaseClause(caseAt, label, body));
                SkipSemicolons();
            }
            Expect("endswitch");
            return new SwitchStmt(at, value, cases);
        }
        if (Accept("for"))
        {
            var variable = Designator();
            Expect("=");
            var from = Expression();
            Expect("to");
            var to = Expression();
            Expect("do");
            var body = Block();
            Expect("endfor");
            return new ForStmt(at, variable, from, to, body);
        }
        if (Accept("while"))
        {
            var cond = Expression();
            Expect("do");
            var body = Block();
            Expect("endwhile");
            return new WhileStmt(at, cond, body);
        }
        if (Accept("return"))
        {
            Expr? value = At(";") || (Peek().Kind == TokenKind.Identifier && BlockEnds.Contains(Peek().Text)) ? null : Expression();
            return new ReturnStmt(at, value);
        }
        var target = Designator();
        if (Accept("=")) return new AssignStmt(at, target, Expression());
        return new ExprStmt(at, target);
    }

    // ------------------------------------------------------------------ expressions

    private static bool IsRelational(Token t) =>
        t.Kind == TokenKind.Symbol && t.Text is "==" or "<>" or "!=" or "<" or ">" or "<=" or ">=" or "=";

    private Expr Expression()
    {
        var left = Simple();
        if (IsRelational(Peek()))
        {
            var op = Next();
            var right = Simple();
            var text = op.Text switch { "=" => "==", "!=" => "<>", _ => op.Text };
            left = new BinaryExpr(op, text, left, right);
        }
        return left;
    }

    private Expr Simple()
    {
        Expr left;
        if (At("-") || At("+"))
        {
            var op = Next();
            left = new UnaryExpr(op, op.Text, Term());
        }
        else left = Term();
        while (At("+") || At("-") || At("or"))
        {
            var op = Next();
            left = new BinaryExpr(op, op.Text.ToLowerInvariant(), left, Term());
        }
        return left;
    }

    private Expr Term()
    {
        var left = Factor();
        while (At("*") || At("/") || At("and") || At("mod") || At("div"))
        {
            var op = Next();
            left = new BinaryExpr(op, op.Text.ToLowerInvariant(), left, Factor());
        }
        return left;
    }

    private Expr Factor()
    {
        var at = Peek();
        switch (at.Kind)
        {
            case TokenKind.Number: _p++; return new NumberLit(at, at.Number);
            case TokenKind.String: _p++; return new StringLit(at, at.Text);
        }
        if (Accept("not")) return new UnaryExpr(at, "not", Factor());
        if (Accept("-")) return new UnaryExpr(at, "-", Factor());
        if (Accept("("))
        {
            var e = Expression();
            Expect(")");
            return e;
        }
        if (at.Kind == TokenKind.Identifier) return Designator();
        throw Error("expected an expression");
    }

    private Expr Designator()
    {
        var name = ExpectIdentifier();
        Expr e = Accept("(") ? new CallExpr(name, name.Text, Arguments()) : new NameExpr(name, name.Text);
        while (true)
        {
            if (At("["))
            {
                var at = Next();
                var idx = new List<Expr>();
                do idx.Add(Expression()); while (Accept(","));
                Expect("]");
                e = new IndexExpr(at, e, idx);
            }
            else if (At(".") && Peek(1).Kind == TokenKind.Identifier)
            {
                var at = Next();
                var member = Next().Text;
                IReadOnlyList<Expr>? args = Accept("(") ? Arguments() : null;
                e = new MemberExpr(at, e, member, args);
            }
            else return e;
        }
    }

    private List<Expr> Arguments()
    {
        var args = new List<Expr>();
        if (Accept(")")) return args;
        do args.Add(Expression()); while (Accept(","));
        Expect(")");
        return args;
    }
}
