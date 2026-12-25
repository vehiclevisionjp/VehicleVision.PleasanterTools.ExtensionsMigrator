using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;
using VehicleVision.PleasanterTools.DotNetClient;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>環境変数（<c>VVPT_PLEASANTER_*</c>）から Pleasanter の接続設定を作る。旧名は読まない。</summary>
/// <remarks>
/// DotNetClient の <c>PleasanterOptions.FromEnvironment()</c> は <c>VVPT_PLEASANTER_API_KEY_FILE</c> を読まないため、ここで作る。
/// API キーは、製品群で共通の <see cref="PleasanterApiKey"/> で読む。接続先の検査は DotNetClient が通信の前に行う。
/// </remarks>
public static class PleasanterEnvironment
{
    /// <summary>接続設定を作る。足りない・両方指定・ファイルが読めないときは <see cref="UsageException"/>（値は出さない）。</summary>
    public static PleasanterOptions FromEnvironment(Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        var baseUrl = getEnvironmentVariable(PleasanterEnvironmentNames.BaseUrl);
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new UsageException($"Environment variable {PleasanterEnvironmentNames.BaseUrl} is not set.");
        }

        // 空と空白だけの値は未設定として扱う（DotNetClient は、空白だけの API キーを通信の時点で拒否するため、読み込みの時点で止める）
        var apiKey = PleasanterApiKey.Resolve(getEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new UsageException(
                $"Environment variable {PleasanterEnvironmentNames.ApiKey} is not set. Set it or {PleasanterEnvironmentNames.ApiKeyFile}.");
        }

        return new PleasanterOptions { BaseUrl = baseUrl, ApiKey = apiKey };
    }
}
