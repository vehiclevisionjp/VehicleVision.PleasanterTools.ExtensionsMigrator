using System.Globalization;
using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Inventory;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Ledger;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Plan;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Engine.Target;

namespace VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

/// <summary>ソースと対象の Extensions API（読み取りだけ）を照合し、変更を伴わない plan を出す。</summary>
public sealed class PlanCommand(Func<HttpClient> httpClientFactory, TimeProvider? clock = null) : ICommand
{
    public CommandSpec Spec { get; } = new(
        "plan",
        "Compare the source with the target API (read-only; env: VVPT_PLEASANTER_*).",
        [
            .. SourceOptions.All,
            new() { Name = "tenant-id", Description = "Tenant ID of the target.", Kind = OptionKind.Value, ValueName = "NUMBER", Required = true },
            SourceOptions.Path("ledger", "FILE", "Ledger file."),
            SourceOptions.Path("out", "FILE", "Write the plan JSON to this file."),
        ]);

    public async Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var (engine, provider) = SourceOptions.CreateEngine(context.Options);
        if (!int.TryParse(context.Options.Value("tenant-id"), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId))
        {
            throw new UsageException("Option --tenant-id must be a number.");
        }

        var outPath = SourceOptions.OutputPath(context.Options, provider);
        var options = PleasanterEnvironment.FromEnvironment(context.GetEnvironmentVariable);
        var urlProblem = TargetUrl.Validate(options.BaseUrl);
        if (urlProblem is not null)
        {
            throw new UsageException(urlProblem);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var report = engine.Run();
        LedgerFile ledger;
        try
        {
            var ledgerPath = context.Options.Value("ledger");
            ledger = ledgerPath is null ? LedgerFile.Empty(report.SourceId) : LedgerFile.Load(ledgerPath, report.SourceId);
        }
        catch (LedgerCorruptException ex)
        {
            return context.Fail(Spec.Name, "LedgerCorrupt", ex.Message);
        }

        using var httpClient = httpClientFactory();
        var listed = await new ExtensionsApiClient(new PleasanterGateway(httpClient, options))
            .ListAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!listed.IsSuccess)
        {
            return context.Fail(Spec.Name, "ApiRequestFailed", listed.FailureReason ?? "The API request failed.");
        }

        var plan = PlanBuilder.Build(report, listed.Records, ledger, options.BaseUrl, tenantId, (clock ?? TimeProvider.System).GetUtcNow());
        if (outPath is not null)
        {
            InventoryJson.WriteAtomic(outPath, PlanBuilder.Serialize(plan));
        }

        // 衝突・ブロックがある plan は、検査の失敗（終了コード 1）。plan のファイルは書いたうえで返す
        List<CliIssue> errors = [];
        foreach (var (action, text) in new[] { ("Conflict", "conflict with the target"), ("Blocked", "are blocked") })
        {
            if (plan.ActionCounts[action] > 0)
            {
                errors.Add(new CliIssue(action, $"{plan.ActionCounts[action]} setting(s) {text}."));
            }
        }

        var exitCode = errors.Count == 0 ? ExitCodeValues.Success : ExitCodeValues.Failure;
        if (context.Json())
        {
            return context.WriteJson(Spec.Name, exitCode, errors, writeFields: writer =>
            {
                writer.WriteString("planId", plan.PlanId);
                writer.WriteCounts("actions", plan.ActionCounts);
                writer.WriteString("sourceId", plan.SourceId);
                writer.WriteString("targetBaseUrl", plan.Target.BaseUrl);
                writer.WriteNumber("tenantId", plan.Target.TenantId);
                writer.WriteNumber("recordsRead", plan.Target.RecordsRead);
                writer.WriteNumber("recordsInTenant", plan.Target.RecordsInTenant);
                writer.WriteNumber("recordsInOtherTenants", plan.Target.RecordsInOtherTenants);
                writer.WriteNumber("unmanagedTargetRecords", plan.UnmanagedTargetRecords);
                writer.WriteBoolean("written", outPath is not null);
            });
        }

        var output = context.Output;
        output.Result($"Plan {plan.PlanId[..12]}  Source: {plan.SourceId}  Target: {plan.Target.BaseUrl} (tenant {plan.Target.TenantId})");
        output.Result($"Target records read: {plan.Target.RecordsRead} (in tenant {plan.Target.RecordsInTenant}, other tenants {plan.Target.RecordsInOtherTenants})");
        foreach (var pair in plan.ActionCounts)
        {
            output.Result($"  {pair.Key,-14} {pair.Value,4}");
        }

        output.Result($"Target records not managed by this source: {plan.UnmanagedTargetRecords} (never deleted by the tool)");
        if (outPath is not null)
        {
            output.Info("Plan written.");
        }

        if (exitCode == ExitCodeValues.Success)
        {
            output.Ok("Plan finished.");
        }
        else
        {
            output.Result("The plan has conflicts or blocked settings. Resolve them before any change command.");
        }

        return exitCode;
    }
}
