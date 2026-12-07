namespace RodMachado.Abl;

// ------------------------------------------------------------------ expressions

public abstract record Expr(Token At);
public sealed record NumberLit(Token At, double Value) : Expr(At);
public sealed record StringLit(Token At, string Value) : Expr(At);
/// <summary>A bare name: variable, constant, or a function called without parentheses.</summary>
public sealed record NameExpr(Token At, string Name) : Expr(At);
public sealed record IndexExpr(Token At, Expr Target, IReadOnlyList<Expr> Indexes) : Expr(At);
/// <summary>obj.Member, or obj.Method(args) when Args is not null.</summary>
public sealed record MemberExpr(Token At, Expr Target, string Member, IReadOnlyList<Expr>? Args) : Expr(At);
public sealed record CallExpr(Token At, string Name, IReadOnlyList<Expr> Args) : Expr(At);
public sealed record UnaryExpr(Token At, string Op, Expr Operand) : Expr(At);
public sealed record BinaryExpr(Token At, string Op, Expr Left, Expr Right) : Expr(At);

// ------------------------------------------------------------------ statements

public abstract record Stmt(Token At);
public sealed record AssignStmt(Token At, Expr Target, Expr Value) : Stmt(At);
public sealed record ExprStmt(Token At, Expr Expr) : Stmt(At);
public sealed record IfStmt(Token At, Expr Condition, IReadOnlyList<Stmt> Then, IReadOnlyList<Stmt> Else) : Stmt(At);
public sealed record CaseClause(Token At, Expr Label, IReadOnlyList<Stmt> Body);
public sealed record SwitchStmt(Token At, Expr Value, IReadOnlyList<CaseClause> Cases) : Stmt(At);
public sealed record ForStmt(Token At, Expr Variable, Expr From, Expr To, IReadOnlyList<Stmt> Body) : Stmt(At);
public sealed record WhileStmt(Token At, Expr Condition, IReadOnlyList<Stmt> Body) : Stmt(At);
public sealed record ReturnStmt(Token At, Expr? Value) : Stmt(At);

// ------------------------------------------------------------------ declarations

/// <summary>A variable: type name (Number, String, Aircraft...), array dimensions (empty for scalars).</summary>
public sealed record VarDecl(Token At, string Name, string Type, IReadOnlyList<Expr> Dimensions, bool IsStatic);
public sealed record ConstDecl(Token At, string Name, Expr Value);
public sealed record Param(string Name, string Type);
public sealed record FunctionDecl(Token At, string Name, IReadOnlyList<Param> Params, string? ReturnType,
                                  IReadOnlyList<VarDecl> Locals, IReadOnlyList<Stmt> Body);

public sealed record ModuleDecl(string Name, IReadOnlyList<ConstDecl> Constants, IReadOnlyList<VarDecl> Variables,
                                IReadOnlyList<FunctionDecl> Functions, IReadOnlyList<Stmt> Body);
