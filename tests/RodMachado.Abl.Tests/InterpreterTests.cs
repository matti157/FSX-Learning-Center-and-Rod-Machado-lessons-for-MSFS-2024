using RodMachado.Abl;

namespace RodMachado.Abl.Tests;

public class InterpreterTests
{
    private sealed class Host : IAblHost
    {
        public List<string> Output { get; } = [];
        public bool TryCallBuiltin(string name, IReadOnlyList<AblValue> args, out AblValue result)
        {
            result = AblValue.Zero;
            if (!name.Equals("Print", StringComparison.OrdinalIgnoreCase)) return false;
            Output.Add(args[0].AsString);
            return true;
        }
        public void Print(string text) => Output.Add(text);
    }

    private static (Interpreter Abl, Host Host) Run(string code, string declarations = "", int frames = 1)
    {
        var source = $"module T;\nconst\n kTen = 10;\nvar\n static number n;\n static string s;\n static number[3,2] grid;\n{declarations}\ncode\n{code}\nendmodule.";
        var host = new Host();
        var abl = new Interpreter(Parser.ParseModule(source, "t.abl", null), host);
        abl.Start();
        for (var i = 0; i < frames; i++) abl.RunFrame();
        return (abl, host);
    }

    [Fact]
    public void PascalPrecedence_AndBindsTighterThanComparison()
    {
        // FSX student lesson 7: "nLon >= -122.73 and bWarnHeading" is nLon >= (-122.73 and bWarnHeading)
        var (abl, _) = Run("n = -122.8 >= -122.73 and 1;");
        Assert.Equal(0, abl.Read("n")!.Value.AsNumber);
        (abl, _) = Run("n = (1 + 2) * 3 - 4 / 2;");
        Assert.Equal(7, abl.Read("n")!.Value.AsNumber);
    }

    [Fact]
    public void Concat_AppendsNumbersAndStringsByReference()
    {
        var (abl, _) = Run("s = \"Speed \"; concat(s, 75); concat(s, \" knots\");");
        Assert.Equal("Speed 75 knots", abl.Read("s")!.Value.AsString);
    }

    [Fact]
    public void ControlFlow_SwitchForWhileAndFunctions()
    {
        const string decl = """
            function Twice(number x):number;
            code
                return (x * 2);
            endfunction;
            function Bump;
            code
                n = n + 1;
            endfunction;
            """;
        var (abl, host) = Run("""
            n = 0;
            for n = 0 to 2 do grid[n,1] = Twice(n); endfor;
            while (n < kTen) do Bump; endwhile;
            switch (grid[2,1])
                case 3: Print("three"); endcase;
                case 4: Print("four"); endcase;
            endswitch;
            if not (n == 10) then Print("bad"); else Print("ten"); endif;
            """, decl);
        Assert.Equal(["four", "ten"], host.Output);
        Assert.Equal(10, abl.Read("n")!.Value.AsNumber);
    }

    [Fact]
    public void NonStaticVariablesResetEveryFrame()
    {
        var (abl, _) = Run("m = m + 1; n = n + 1;", "number m;", frames: 3);
        Assert.Equal(3, abl.Read("n")!.Value.AsNumber);
        Assert.Equal(1, abl.Read("m")!.Value.AsNumber);
    }
}
