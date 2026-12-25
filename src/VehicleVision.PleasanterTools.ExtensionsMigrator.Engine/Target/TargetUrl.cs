using VehicleVision.PleasanterTools.DotNetClient;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Target;

/// <summary>接続先 URL の検査。API キーをリクエストのボディに載せるため、平文の通信と別ホストへの転送を許さない。</summary>
public static class TargetUrl
{
    /// <summary>URL の検査だけに使う仮の API キー。送信しない。</summary>
    private const string ValidationOnlyApiKey = "url-validation-only";

    /// <summary>DotNetClient と同じ規則で検査する（https のみ。ループバックだけ http 可。資格情報・クエリ・フラグメントは不可）。</summary>
    /// <remarks>
    /// 通信の前に使い方の誤りとして止めるための事前検査。規則は DotNetClient の <see cref="PleasanterOptions.Validate"/> と同一にするため、
    /// 自前では持たない。DotNetClient の説明は日本語なので、コンソールに出す説明は固定の英語にする（URL や API キーは含めない）。
    /// DotNetClient 0.6.0 以降の <see cref="PleasanterOptions.Validate"/> は認証の設定（API キーか Cookie のちょうど 1 つ）も検査するため、
    /// URL だけを検査できるよう、送らない仮の API キーを入れる（通信はしない）。
    /// </remarks>
    /// <returns>問題があれば説明。無ければ <c>null</c>。</returns>
    public static string? Validate(string baseUrl)
    {
        try
        {
            new PleasanterOptions { BaseUrl = baseUrl, ApiKey = ValidationOnlyApiKey }.Validate();
            return null;
        }
        catch (ArgumentException)
        {
            return "The base URL cannot be used. Use an absolute https URL (http only for loopback) without credentials, query or fragment.";
        }
    }

    /// <summary>plan に残す識別情報。スキームとホスト（とポート・パス）だけで、秘密は含まない。</summary>
    public static string Describe(string baseUrl)
    {
        var uri = new Uri(baseUrl);
        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }
}
