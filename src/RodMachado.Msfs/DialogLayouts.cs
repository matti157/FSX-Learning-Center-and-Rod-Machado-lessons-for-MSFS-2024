namespace RodMachado.Msfs;

/// <summary>
/// Candidate parameter layouts for the instructor dialog action.
/// The SDK lists the parameters of DialogAction / InstructorDialogAction but does not
/// document exactly which ones SimConnect_ExecuteAction expects, so the prototype
/// tries these and reports which one MSFS accepts (see the Instructor "say" command).
/// </summary>
public sealed record DialogLayout(string Name, string ActionId, Func<string, string?, string?, byte[]> Build)
{
    /// <summary>Local user target GUID from the SimConnect Actions documentation.</summary>
    public static readonly Guid LocalUser = new("8B7615FA-BBBF-4baa-B959-5EF4F59BB575");

    public static IReadOnlyList<DialogLayout> All { get; } =
    [
        new("dialog-min", "DialogAction", (text, sound, package) => new ActionParams()
            .String(text).String(sound ?? "").String(package ?? "").ToArray()),

        new("dialog-delay", "DialogAction", (text, sound, package) => new ActionParams()
            .String(text).String(sound ?? "").String(package ?? "").Float(0).ToArray()),

        new("dialog-full", "DialogAction", (text, sound, package) => new ActionParams()
            .String(text).String(sound ?? "").String(package ?? "").Float(0)
            .Guid(LocalUser).Bool(true).String("DEFAULT").Int32(0).Bool(true).ToArray()),

        new("instructor-min", "InstructorDialogAction", (text, sound, _) => new ActionParams()
            .String(text).String(sound ?? "").ToArray()),

        new("instructor-full", "InstructorDialogAction", (text, sound, _) => new ActionParams()
            .String(text).String(sound ?? "").Float(0)
            .Guid(LocalUser).Bool(true).String("DEFAULT").Int32(0).Bool(true).ToArray()),
    ];

    public static DialogLayout Get(string name) =>
        All.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Unknown dialog layout '{name}'. Known: {string.Join(", ", All.Select(l => l.Name))}");
}
