using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Target;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>接続先へ届き、API キーが拒否されないことを確かめる。何も書かない。</summary>
public sealed class CheckCommand(Func<HttpClient> httpClientFactory) : ICommand
{
    public CommandSpec Spec { get; } = new(
        "check",
        "Check the API connection (env: VVPT_PLEASANTER_BASE_URL, VVPT_PLEASANTER_API_KEY or _FILE).",
        []);

    public async Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var options = PleasanterEnvironment.FromEnvironment(context.GetEnvironmentVariable);
        var urlProblem = TargetUrl.Validate(options.BaseUrl);
        if (urlProblem is not null)
        {
            throw new UsageException(urlProblem);
        }

        using var httpClient = httpClientFactory();
        var client = new PleasanterGateway(httpClient, options);
        var connected = await client.CheckConnectionAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!connected)
        {
            return context.Fail(Spec.Name, "ConnectionFailed", "Connection failed.");
        }

        if (context.Json())
        {
            return context.WriteJson(Spec.Name, ExitCodeValues.Success, []);
        }

        context.Output.Ok("Connected.");
        return ExitCodeValues.Success;
    }
}
