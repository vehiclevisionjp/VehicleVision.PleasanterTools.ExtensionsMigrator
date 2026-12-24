using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>製品群で共通の書式と補完のための定義（実際の解析は <see cref="CommandLineApp"/> と <see cref="ParsedArguments"/>）。</summary>
internal static class CommonSyntax
{
    private static readonly HashSet<string> PathOptions = new(StringComparer.Ordinal) { "source", "rules", "out", "inventory", "ledger" };

    public static ToolSpec Tool(IReadOnlyList<ICommand> commands, string version) => new(
        "extensions-migrator",
        "Move Pleasanter extensions from files to the Extensions table.",
        version,
        [.. commands.Select(command => new CommandSpec(command.Name, command.Summary,
        [
            .. command.ValueOptions.Select(o => Option(o) with
            {
                Kind = OptionKind.Value,
                ValueCompletion = PathOptions.Contains(o[2..]) ? OptionValueCompletion.File : OptionValueCompletion.None,
            }),
            .. command.FlagOptions.Select(Option),
        ]))]);

    private static OptionSpec Option(string option) => new() { Name = option[2..], Description = $"The {option} option." };
}
