using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>コマンド。引数の定義（解析・ヘルプ・補完の元）と実行を持つ。</summary>
public interface ICommand
{
    /// <summary>コマンドの定義（名前・説明・オプション）。</summary>
    CommandSpec Spec { get; }

    /// <summary>
    /// 実行する。終了コードを返す。使い方・設定の誤りは <see cref="UsageException"/> を投げる
    /// （<c>[ERROR]</c> と終了コード 2 にする処理は <see cref="CliApplication"/> が持つ）。
    /// </summary>
    Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken);
}
