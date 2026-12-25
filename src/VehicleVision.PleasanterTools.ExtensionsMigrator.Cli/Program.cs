using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.DotNetClient;
using VehicleVision.PleasanterTools.ExtensionsMigrator.Cli;

var app = new CommandLineApp(
[
    new CheckCommand(CreateHttpClient),
    new InventoryCommand(),
    new ValidateCommand(),
    new PlanCommand(CreateHttpClient),
]);

// Ctrl+C は、1 回目で安全な所で止め、2 回目ですぐ終了する（どちらも 130）
return await CliApplication.RunWithConsoleAsync(app.Tool, app.Handlers, args);

// API キーはリクエストのボディに載せるため、リダイレクトは辿らない（別ホストへ漏らさない。DotNetClient の PleasanterHttp: AllowAutoRedirect = false・Cookie 無し）
static HttpClient CreateHttpClient() => PleasanterHttp.CreateClient();
