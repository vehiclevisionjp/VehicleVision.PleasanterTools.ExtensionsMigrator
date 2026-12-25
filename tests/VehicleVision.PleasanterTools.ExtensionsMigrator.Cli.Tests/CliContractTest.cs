using System.Net;
using System.Text;
using VehicleVision.PleasanterTools.Core.Cli.Testing;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli.Tests;

/// <summary>CLI の共通仕様の契約テスト。対象 API はスタブ、ソースは合成データ。</summary>
public sealed class CliContractTest : CliContractTests, IDisposable
{
    private const string Key = "contract-api-key-0123456789";

    private static readonly IReadOnlyDictionary<string, string> Env = new Dictionary<string, string>
    {
        ["VVPT_PLEASANTER_BASE_URL"] = "https://pleasanter.example.invalid",
        ["VVPT_PLEASANTER_API_KEY"] = Key,
    };

    private readonly string root = Path.Combine(Path.GetTempPath(), "em-contract-" + Guid.NewGuid().ToString("N"));

    public CliContractTest()
    {
        Put("source/ExtendedScripts/a.js", "1");
        Put("review/ExtendedSqls/broken.json", "{");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    protected override CliContract CreateContract()
    {
        var source = Path.Combine(root, "source");
        var review = Path.Combine(root, "review");
        var missing = Path.Combine(root, "missing");
        var app = CreateApp(HttpStatusCode.OK, "[]");
        var denied = CreateApp(HttpStatusCode.Unauthorized, "[]");
        var conflict = CreateApp(
            HttpStatusCode.OK,
            "[{\"ExtensionId\":1,\"ExtensionType\":\"Script\",\"ExtensionName\":\"a.js\",\"Body\":\"other\"}]");

        var scenarios = new List<CliScenario>();
        foreach (var json in new[] { false, true })
        {
            CliScenario Scenario(string name, CliOutcome outcome, params string[] args) => new()
            {
                Name = json ? name + " json" : name,
                Args = json ? [.. args, "--json"] : args,
                Outcome = outcome,
                Environment = Env,
                Json = json ? CliJsonKind.Result : CliJsonKind.None,
                Command = args[0],
                RequiresOkLine = true,
                Secrets = [Key],
            };

            scenarios.Add(Scenario("check", CliOutcome.Success, "check"));
            scenarios.Add(Scenario("inventory", CliOutcome.Success, "inventory", "--source", source));
            scenarios.Add(Scenario("inventory missing source", CliOutcome.UsageError, "inventory", "--source", missing));
            scenarios.Add(Scenario("validate", CliOutcome.Success, "validate", "--source", source));
            scenarios.Add(Scenario("validate needs review", CliOutcome.CheckFailed, "validate", "--source", review));
            scenarios.Add(Scenario("validate unreadable inventory", CliOutcome.UsageError, "validate", "--source", source, "--inventory", missing));
            scenarios.Add(Scenario("plan", CliOutcome.Success, "plan", "--source", source, "--tenant-id", "1"));
            scenarios.Add(Scenario("extra argument", CliOutcome.UsageError, "check", "extra"));
        }

        scenarios.Add(new CliScenario { Name = "completion", Args = ["completion", "bash"], Outcome = CliOutcome.Success });
        scenarios.Add(new CliScenario { Name = "interrupted", Args = ["check"], Outcome = CliOutcome.Interrupted, Environment = Env });

        // 接続先の結果を変えるシナリオは、別のアプリで実行する
        var run = CliContract.RunnerFor(app.Tool, app.Handlers);
        var runDenied = CliContract.RunnerFor(denied.Tool, denied.Handlers);
        var runConflict = CliContract.RunnerFor(conflict.Tool, conflict.Handlers);
        foreach (var json in new[] { false, true })
        {
            string[] suffix = json ? ["--json"] : [];
            scenarios.Add(new CliScenario
            {
                Name = json ? "check denied json" : "check denied",
                Args = ["check", "--denied", .. suffix],
                Outcome = CliOutcome.Failed,
                Environment = Env,
                Json = json ? CliJsonKind.Result : CliJsonKind.None,
                Secrets = [Key],
            });
            scenarios.Add(new CliScenario
            {
                Name = json ? "plan conflict json" : "plan conflict",
                Args = ["plan", "--conflict", "--source", source, "--tenant-id", "1", .. suffix],
                Outcome = CliOutcome.CheckFailed,
                Environment = Env,
                Json = json ? CliJsonKind.Result : CliJsonKind.None,
                Command = "plan",
                Secrets = [Key],
            });
        }

        return new CliContract
        {
            Name = "extensions-migrator",
            Tool = app.Tool,
            Run = (args, stdout, stderr, input, env, cancellationToken) =>
            {
                // 先頭の次の印（--denied・--conflict）は、使うスタブを選ぶためだけのもの。CLI には渡さない
                var runner = args.Contains("--denied") ? runDenied : args.Contains("--conflict") ? runConflict : run;
                return runner([.. args.Where(a => a is not ("--denied" or "--conflict"))], stdout, stderr, input, env, cancellationToken);
            },
            Scenarios = scenarios,
            ArgumentForms =
            [
                new CliArgumentForms
                {
                    Name = "validate",
                    Forms =
                    [
                        ["validate", "--source", source],
                        ["validate", "-source", source],
                        ["validate", "/SOURCE:" + source],
                        ["validate", "--source=" + source],
                        ["VALIDATE", "--source", source],
                    ],
                },
            ],
        };
    }

    private static CommandLineApp CreateApp(HttpStatusCode status, string data)
    {
        HttpClient Client() => new(new StubHandler(status, $"{{\"StatusCode\":{(int)status},\"Response\":{{\"Data\":{data}}}}}"));

        return new CommandLineApp([new CheckCommand(Client), new InventoryCommand(), new ValidateCommand(), new PlanCommand(Client)]);
    }

    private void Put(string relative, string text)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
