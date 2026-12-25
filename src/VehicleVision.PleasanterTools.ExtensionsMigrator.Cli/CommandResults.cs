using System.Text.Json;
using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>コマンドの結果の出し方（<c>--json</c> の枠と、終了コード）。</summary>
internal static class CommandResults
{
    internal static bool Json(this CommandContext context) => context.Options.Flag(StandardOptions.JsonName);

    /// <summary><c>--json</c> の枠を書いて、終了コードを返す。</summary>
    internal static int WriteJson(
        this CommandContext context,
        string command,
        int exitCode,
        IReadOnlyList<CliIssue> errors,
        IReadOnlyList<CliIssue>? warnings = null,
        Action<Utf8JsonWriter>? writeFields = null)
    {
        context.Output.WriteJson(command, exitCode == ExitCodeValues.Success, exitCode, errors, warnings ?? [], writeFields);
        return exitCode;
    }

    /// <summary>実行時の失敗。<c>[ERROR]</c> を出し、<c>--json</c> なら枠も出して、終了コード 1 を返す。</summary>
    internal static int Fail(this CommandContext context, string command, string code, string message)
    {
        context.Output.Error(message);
        return context.Json()
            ? context.WriteJson(command, ExitCodeValues.Failure, [new CliIssue(code, message)])
            : ExitCodeValues.Failure;
    }

    /// <summary>項目名と値の組を、入れ子のオブジェクトとして書く。</summary>
    internal static void WriteCounts(this Utf8JsonWriter writer, string name, IReadOnlyDictionary<string, int> counts)
    {
        writer.WriteStartObject(name);
        foreach (var pair in counts)
        {
            writer.WriteNumber(pair.Key, pair.Value);
        }

        writer.WriteEndObject();
    }
}
