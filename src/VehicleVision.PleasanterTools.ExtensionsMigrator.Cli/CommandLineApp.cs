using System.Reflection;
using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>ツールの定義と、コマンドの対応をまとめる入口。解析・ヘルプ・版・エラーの扱いは <see cref="CliApplication"/> が持つ。</summary>
public sealed class CommandLineApp
{
    /// <summary>コマンドから作る。<c>completion</c> は常に足す。</summary>
    public CommandLineApp(IReadOnlyList<ICommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Tool = new ToolSpec(
            "extensions-migrator",
            "Move Pleasanter extensions from files to the Extensions table.",
            Version(),
            [.. commands.Select(command => command.Spec), CompletionCommand.Spec],
            [StandardOptions.Json]);

        var handlers = commands.ToDictionary(
            command => command.Spec.Name,
            command => (CommandHandler)command.RunAsync,
            StringComparer.Ordinal);
        var completion = CompletionCommand.CreateHandler(Tool);
        handlers[CompletionCommand.Name] = (context, cancellationToken) =>
            context.Options.Flag(StandardOptions.JsonName)
                ? throw new UsageException("Option --json is not supported by completion.")
                : completion(context, cancellationToken);
        Handlers = handlers;
    }

    /// <summary>ツールの定義。</summary>
    public ToolSpec Tool { get; }

    /// <summary>コマンド名からハンドラーへの対応。</summary>
    public IReadOnlyDictionary<string, CommandHandler> Handlers { get; }

    /// <summary>実行する。画面への出力と環境変数は差し替えられる（色は付けない）。</summary>
    public Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<string, string?> getEnvironmentVariable,
        CancellationToken cancellationToken = default) =>
        CliApplication.RunAsync(Tool, Handlers, args, output, error, TextReader.Null, getEnvironmentVariable, cancellationToken);

    private static string Version() =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+')[0] ?? "unknown";
}
