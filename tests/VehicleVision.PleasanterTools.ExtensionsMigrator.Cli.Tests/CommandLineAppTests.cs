using System.Net;
using VehicleVision.PleasanterTools.Core.Contracts;
using VehicleVision.PleasanterTools.DotNetClient;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli.Tests;

public sealed class CommandLineAppTests
{
    [Theory]
    [InlineData("validate", "-?")]
    [InlineData("validate", "/?")]
    [InlineData("/?")]
    public async Task 共通のヘルプの書式でヘルプを出す(params string[] args)
    {
        var result = await RunAsync(CreateApp(), args);

        Assert.Equal(0, result.Code);
        Assert.Contains("Usage:", result.Out);
    }

    [Theory]
    [InlineData("-source", "no-such-directory")]
    [InlineData("/SOURCE:no-such-directory")]
    public async Task 共通の書式は既存の書式と同じ結果になる(params string[] options)
    {
        var expected = await RunAsync(CreateApp(), ["validate", "--source", "no-such-directory"]);

        var result = await RunAsync(CreateApp(), ["validate", .. options]);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("powershell")]
    [InlineData("bash")]
    [InlineData("zsh")]
    public async Task 補完のスクリプトを出す(string shell)
    {
        var result = await RunAsync(CreateApp(), ["completion", shell]);

        Assert.Equal(0, result.Code);
        Assert.Contains("extensions-migrator", result.Out);
    }

    private const string SecretKey = "test-secret-key-0123456789";

    private static CommandLineApp CreateApp(Func<HttpClient>? factory = null) => new(
    [
        new CheckCommand(factory ?? (() => new HttpClient(new FixedHandler(HttpStatusCode.OK)))),
        new InventoryCommand(),
    ]);

    private static async Task<(int Code, string Out, string Err)> RunAsync(
        CommandLineApp app,
        string[] args,
        Func<string, string?>? env = null)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await app.RunAsync(args, output, error, env ?? (_ => null), CancellationToken.None);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task 引数が無ければ使い方を標準エラーへ出して_2_で終わる()
    {
        var result = await RunAsync(CreateApp(), []);

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("Usage:", result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task help_は標準出力へ出して_0_で終わる()
    {
        var result = await RunAsync(CreateApp(), ["--help"]);

        Assert.Equal(ExitCodeValues.Success, result.Code);
        Assert.Contains("inventory", result.Out, StringComparison.Ordinal);
        Assert.Contains("completion", result.Out, StringComparison.Ordinal);
        Assert.Contains("VVPT_PLEASANTER_API_KEY", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 未知のコマンドは_2_で終わる()
    {
        var result = await RunAsync(CreateApp(), ["unknown"]);

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("[ERROR] Unknown command: unknown", result.Err, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("check", "extra")]
    [InlineData("inventory", "--source", ".", "extra")]
    public async Task 余った引数は黙って無視せず_2_で終わり_何も実行しない(params string[] args)
    {
        var app = CreateApp(() => throw new InvalidOperationException("通信してはならない"));

        var result = await RunAsync(app, args, Environment);

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("[ERROR] Unknown option or argument: extra", result.Err, StringComparison.Ordinal);
        Assert.Empty(result.Out);
    }

    [Fact]
    public async Task 仕様に無いオプションは黙って無視せず_2_で終わる()
    {
        var result = await RunAsync(CreateApp(), ["check", "--nope"]);

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("Unknown option: --nope", result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 環境変数が無ければ_2_で終わり_値は出さない()
    {
        var result = await RunAsync(CreateApp(), ["check"]);

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("[ERROR] Environment variable VVPT_PLEASANTER_BASE_URL is not set.", result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task check_は接続できれば_0_を返し_API_キーを出力しない()
    {
        var result = await RunAsync(CreateApp(), ["check"], Environment);

        Assert.Equal(ExitCodeValues.Success, result.Code);
        Assert.Equal("[OK] Connected." + System.Environment.NewLine, result.Out);
        Assert.DoesNotContain(SecretKey, result.Out + result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task check_は認証に失敗したら_1_を返し_API_キーを出力しない()
    {
        var app = CreateApp(() => new HttpClient(new FixedHandler(HttpStatusCode.Unauthorized)));

        var result = await RunAsync(app, ["check"], Environment);

        Assert.Equal(ExitCodeValues.Failure, result.Code);
        Assert.DoesNotContain(SecretKey, result.Out + result.Err, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task check_は空か空白だけの_API_キーを使い方の誤りにして通信しない(string apiKey)
    {
        var app = CreateApp(() => throw new InvalidOperationException("通信してはならない"));

        var result = await RunAsync(app, ["check"], name => name == "VVPT_PLEASANTER_API_KEY" ? apiKey : Environment(name));

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("VVPT_PLEASANTER_API_KEY", result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void PleasanterOptions_の文字列表現は_API_キーを含まない()
    {
        var options = PleasanterEnvironment.FromEnvironment(Environment);

        Assert.DoesNotContain(SecretKey, options.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task 旧名の環境変数は読まない()
    {
        var app = CreateApp(() => throw new InvalidOperationException("通信してはならない"));

        var result = await RunAsync(app, ["check"], name => name switch
        {
            "PLEASANTER_BASE_URL" => "https://example.invalid",
            "PLEASANTER_API_KEY" => SecretKey,
            _ => null,
        });

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("VVPT_PLEASANTER_BASE_URL is not set", result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void API_キーはファイルから読み_前後の空白と改行を除く()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, $"  {SecretKey}\r\n");

            var options = PleasanterEnvironment.FromEnvironment(FileEnvironment(path));

            Assert.Equal(SecretKey, options.ApiKey);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n")]
    public async Task check_は_API_キーのファイルが読めないか空なら_2_で終わる(string? content)
    {
        var path = Path.Combine(Path.GetTempPath(), "em-key-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (content is not null)
            {
                File.WriteAllText(path, content);
            }

            var app = CreateApp(() => throw new InvalidOperationException("通信してはならない"));
            var result = await RunAsync(app, ["check"], FileEnvironment(path));

            Assert.Equal(ExitCodeValues.UsageError, result.Code);
            Assert.Contains("API key file", result.Err, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task API_キーの値とファイルの両方の指定は_2_で終わる()
    {
        var result = await RunAsync(
            CreateApp(), ["check"], name => name == "VVPT_PLEASANTER_API_KEY_FILE" ? "key.txt" : Environment(name));

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.Contains("Set only one", result.Err, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, result.Out + result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 中断は_130_で終わる()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var output = new StringWriter();

        var code = await CreateApp().RunAsync(["check"], output, new StringWriter(), Environment, cancellation.Token);

        Assert.Equal(ExitCodeValues.Interrupted, code);
        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task completion_は_json_を受けない()
    {
        var result = await RunAsync(CreateApp(), ["completion", "bash", "--json"]);

        Assert.Equal(ExitCodeValues.UsageError, result.Code);
        Assert.DoesNotContain("complete -F", result.Out, StringComparison.Ordinal);
    }

    private static Func<string, string?> FileEnvironment(string path) => name => name switch
    {
        "VVPT_PLEASANTER_BASE_URL" => "https://example.invalid",
        "VVPT_PLEASANTER_API_KEY_FILE" => path,
        _ => null,
    };

    private static string? Environment(string name) => name switch
    {
        "VVPT_PLEASANTER_BASE_URL" => "https://example.invalid",
        "VVPT_PLEASANTER_API_KEY" => SecretKey,
        _ => null,
    };

    private sealed class FixedHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("{}") });
    }
}
