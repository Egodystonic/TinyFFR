#:sdk Microsoft.NET.Sdk.Web
#:property TargetFramework=net11.0

const int DefaultPort = 63330;

if (args.Length > 1 || (args.Length == 1 && !Int32.TryParse(args[0], out _))) {
	Console.Error.WriteLine("Usage: dotnet run run_web_test_server.cs [port]");
	return 1;
}

var port = args.Length == 1 ? Int32.Parse(args[0]) : DefaultPort;
var scriptFolder = (string) AppContext.GetData("EntryPointFileDirectoryPath")!;
var siteFolder = Path.Combine(scriptFolder, "wwwroot");

if (!Directory.Exists(Path.Combine(siteFolder, "_framework"))) {
	Console.Error.WriteLine($"There is no published site in '{siteFolder}'.");
	Console.Error.WriteLine("Publish TinyFFR.Tests.Integrations.Web first, then run the copy of this script in the publish folder.");
	return 1;
}

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions {
	ContentRootPath = scriptFolder,
	WebRootPath = siteFolder
});
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls($"http://localhost:{port}");

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions {
	ServeUnknownFileTypes = true,
	OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
});
app.Lifetime.ApplicationStarted.Register(() => Console.WriteLine($"Serving the TinyFFR web tests at http://localhost:{port}/ (press Ctrl+C to stop)"));
app.Run();
return 0;
