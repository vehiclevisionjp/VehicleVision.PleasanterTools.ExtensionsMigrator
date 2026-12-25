using System.Text.RegularExpressions;
using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Inventory;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary><c>inventory</c>・<c>validate</c>・<c>plan</c> が共有する、ソースと規則の指定と読み込み。</summary>
internal static partial class SourceOptions
{
    internal static OptionSpec Path(string name, string valueName, string description, bool required = false) => new()
    {
        Name = name,
        Description = description,
        Kind = OptionKind.Value,
        ValueName = valueName,
        Required = required,
        ValueCompletion = OptionValueCompletion.File,
    };

    internal static IReadOnlyList<OptionSpec> All { get; } =
    [
        Path("source", "DIRECTORY", "The Parameters directory to read.", required: true),
        new() { Name = "source-id", Description = "Identifier of the source.", Kind = OptionKind.Value, ValueName = "ID", DefaultValue = "local" },
        Path("rules", "FILE", "Rules file (keep, exclude, replace)."),
    ];

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex SourceIdPattern();

    /// <summary>エンジンを作る。引数の誤りは <see cref="UsageException"/>。</summary>
    internal static (InventoryEngine Engine, LocalSourceProvider Provider) CreateEngine(ParsedOptions options)
    {
        var sourceId = options.Value("source-id")!;
        if (!SourceIdPattern().IsMatch(sourceId))
        {
            throw new UsageException("Option --source-id may contain only letters, digits, '.', '_' and '-' (up to 64 characters).");
        }

        var rules = InventoryRules.Empty;
        var rulesPath = options.Value("rules");
        if (rulesPath is not null)
        {
            try
            {
                rules = InventoryRules.Parse(File.ReadAllText(rulesPath));
            }
            catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
            {
                throw new UsageException(ex is FormatException ? ex.Message : "The rules file could not be read.");
            }
        }

        try
        {
            var provider = new LocalSourceProvider(options.Value("source")!);
            return (new InventoryEngine(provider, sourceId, rules), provider);
        }
        catch (DirectoryNotFoundException)
        {
            throw new UsageException("The source directory does not exist.");
        }
    }

    /// <summary><c>--out</c> を返す。ソースの中を指していれば <see cref="UsageException"/>。</summary>
    internal static string? OutputPath(ParsedOptions options, LocalSourceProvider provider)
    {
        var outPath = options.Value("out");
        if (outPath is not null
            && System.IO.Path.GetFullPath(outPath).StartsWith(
                provider.RootPath + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new UsageException("Option --out must not point inside the source directory.");
        }

        return outPath;
    }
}

/// <summary>ソースを棚卸しして、分類を出す。何も書かない（<c>--out</c> の出力先だけ）。</summary>
public sealed class InventoryCommand : ICommand
{
    public CommandSpec Spec { get; } = new(
        "inventory",
        "List the extension files under a Parameters directory and classify them (read-only).",
        [.. SourceOptions.All, SourceOptions.Path("out", "FILE", "Write the inventory JSON to this file.")]);

    public Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var (engine, provider) = SourceOptions.CreateEngine(context.Options);
        var outPath = SourceOptions.OutputPath(context.Options, provider);

        cancellationToken.ThrowIfCancellationRequested();
        var report = engine.Run();
        cancellationToken.ThrowIfCancellationRequested();
        if (outPath is not null)
        {
            InventoryJson.WriteAtomic(outPath, InventoryJson.Serialize(report));
        }

        var errors = report.Diagnostics.Count(d => d.Severity == "error");
        var warnings = report.Diagnostics.Count(d => d.Severity == "warning");
        if (context.Json())
        {
            return Task.FromResult(context.WriteJson(Spec.Name, ExitCodeValues.Success, [], writeFields: writer =>
            {
                writer.WriteString("sourceId", report.SourceId);
                writer.WriteString("ruleSet", report.RuleSet);
                writer.WriteNumber("settings", report.Summary.Units);
                writer.WriteNumber("files", report.Summary.Files);
                writer.WriteCounts("settingsByClassification", report.Summary.UnitsByClassification);
                writer.WriteCounts("filesByClassification", report.Summary.FilesByClassification);
                writer.WriteCounts("diagnostics", new Dictionary<string, int> { ["errors"] = errors, ["warnings"] = warnings });
                writer.WriteBoolean("written", outPath is not null);
            }));
        }

        var output = context.Output;
        output.Result($"Source: {report.SourceId}  Rule set: {report.RuleSet}");
        output.Result($"Settings: {report.Summary.Units}  Files: {report.Summary.Files}");
        foreach (var pair in report.Summary.UnitsByClassification)
        {
            output.Result($"  {pair.Key,-12} settings {pair.Value,4}  files {report.Summary.FilesByClassification[pair.Key],4}");
        }

        output.Result($"Diagnostics: {errors} error(s), {warnings} warning(s). Run 'validate' for details.");
        if (outPath is not null)
        {
            output.Info("Inventory written.");
        }

        output.Ok("Inventory finished.");
        return Task.FromResult(ExitCodeValues.Success);
    }
}

/// <summary>棚卸しをやり直し、変換できないもの・重複・（指定があれば）前回の棚卸しとのずれを検査する。何も書かない。</summary>
public sealed class ValidateCommand : ICommand
{
    public CommandSpec Spec { get; } = new(
        "validate",
        "Validate the conversion and, optionally, compare with a saved inventory (read-only).",
        [.. SourceOptions.All, SourceOptions.Path("inventory", "FILE", "Saved inventory JSON to compare with.")]);

    public Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var (engine, _) = SourceOptions.CreateEngine(context.Options);

        // 検査を始められない（読めない）ときは使い方の誤りなので、何か出力する前に読む
        InventoryReport? saved = null;
        var inventoryPath = context.Options.Value("inventory");
        if (inventoryPath is not null)
        {
            try
            {
                saved = InventoryJson.Deserialize(File.ReadAllText(inventoryPath));
            }
            catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
            {
                throw new UsageException(ex is FormatException ? ex.Message : "The inventory file could not be read.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var report = engine.Run();
        cancellationToken.ThrowIfCancellationRequested();

        var errors = new List<(string Text, CliIssue Issue)>();
        var warnings = new List<(string Text, CliIssue Issue)>();
        foreach (var d in report.Diagnostics)
        {
            (d.Severity == "error" ? errors : warnings).Add((
                $"{d.Severity} [{d.Code}] {d.SourceKey}: {d.Message}",
                new CliIssue(PascalCase(d.Code), d.Message, d.SourceKey)));
        }

        foreach (var drift in saved is null ? [] : InventoryComparer.Compare(saved, report))
        {
            errors.Add(($"error {DriftText(drift)}", DriftIssue(drift)));
        }

        var exitCode = errors.Count == 0 ? ExitCodeValues.Success : ExitCodeValues.Failure;
        if (context.Json())
        {
            return Task.FromResult(context.WriteJson(
                Spec.Name,
                exitCode,
                [.. errors.Select(e => e.Issue)],
                [.. warnings.Select(w => w.Issue)],
                writer => writer.WriteCounts(
                    "checked",
                    new Dictionary<string, int> { ["settings"] = report.Summary.Units, ["files"] = report.Summary.Files })));
        }

        // 見つかった問題は検査の結果なので、stdout へ出す（[ERROR]・[WARN] はコマンド自体の失敗と警告に使う）
        foreach (var (text, _) in warnings.Concat(errors))
        {
            context.Output.Result(text);
        }

        var summary = $"Validation finished: {errors.Count} error(s), {warnings.Count} warning(s).";
        if (exitCode == ExitCodeValues.Success)
        {
            context.Output.Ok(summary);
        }
        else
        {
            context.Output.Result(summary);
        }

        return Task.FromResult(exitCode);
    }

    // InventoryComparer の文は「種類」または「種類: 詳細」の形
    private static string DriftText(string drift)
    {
        var separator = drift.IndexOf(": ", StringComparison.Ordinal);
        return separator < 0 ? $"[{drift}]" : $"[{drift[..separator]}] {drift[(separator + 2)..]}";
    }

    private static CliIssue DriftIssue(string drift)
    {
        var separator = drift.IndexOf(": ", StringComparison.Ordinal);
        var kind = separator < 0 ? drift : drift[..separator];
        var path = separator < 0 || kind == "rule-set-changed" ? null : drift[(separator + 2)..];
        return new CliIssue(PascalCase(kind), drift, path);
    }

    /// <summary><c>duplicate-name</c> のような固定のコードを、<c>--json</c> の <c>code</c> の形（<c>DuplicateName</c>）にする。</summary>
    private static string PascalCase(string code) =>
        string.Concat(code.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
}
