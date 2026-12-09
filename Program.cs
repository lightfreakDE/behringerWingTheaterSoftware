using WingScenes;

if (args.Contains("--sim"))
{
    // Wing-Simulator: dotnet run -- --sim
    await WingSimulator.RunStandaloneAsync();
    return;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
if (builder.Configuration["urls"] is null && Environment.GetEnvironmentVariable("ASPNETCORE_URLS") is null)
    builder.WebHost.UseUrls("http://0.0.0.0:5080"); // auch vom Tablet/Handy erreichbar

var dataFile = Environment.GetEnvironmentVariable("WINGSCENES_DATA") ?? Path.Combine(builder.Environment.ContentRootPath, "show.json");
var store = new ShowStore(dataFile);
var wing = new WingClient();
var engine = new SceneEngine(store, wing);
var sim = new WingSimulator(); // eingebauter Wing-Ersatz zum Testen ohne Pult

var app = builder.Build();

async Task<(string Report, string File)> DiagnoseAsync(string ip)
{
    var report = await WingDiagnostics.RunAsync(ip);
    var file = Path.Combine(builder.Environment.ContentRootPath, "wing-diagnose.txt");
    await File.WriteAllTextAsync(file, report);
    return (report, file);
}
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/show", () => store.Show);
app.MapPut("/api/show", (Show show) =>
{
    static int Count(Show s) => s.Actors.Count + s.Roles.Count + s.Groups.Count + s.Scenes.Count;
    if (Count(show) == 0 && Count(store.Show) > 1)
        return Results.Problem("Leeren Stand nicht gespeichert, das Projekt bleibt erhalten. Bitte Seite neu laden.", statusCode: 409);
    // Laufzeit-Zustand (aktuelle Szene, DCA-Belegung) bleibt serverseitig maßgeblich
    show.CurrentScene = Math.Clamp(store.Show.CurrentScene, -1, show.Scenes.Count - 1);
    show.Assignment = store.Show.Assignment;
    show.Settings.AbsentDca = Math.Clamp(show.Settings.AbsentDca, 2, 16);
    if (show.Settings.AutomixGroup is not ("X" or "Y")) show.Settings.AutomixGroup = "OFF";
    store.Replace(show);
    return Results.Ok();
});

app.MapGet("/api/status", () => new
{
    connected = wing.Connected,
    info = wing.Info,
    current = store.Show.CurrentScene,
    simulator = sim.Running,
    warnings = engine.Warnings,
    dcas = engine.DcaSnapshot(),
    log = engine.Log
});

app.MapGet("/api/plan/{index:int}", (int index) =>
    index >= 0 && index < store.Show.Scenes.Count
        ? Results.Ok(SceneEngine.Plan(store.Show, store.Show.Scenes[index]))
        : Results.NotFound());

app.MapPost("/api/connect", async (ConnectRequest req) =>
{
    try
    {
        if (req.Ip.Trim() is var ip && ip.Length > 0 && ip != "127.0.0.1")
        {
            store.Show.Settings.WingIp = ip; // schon vor dem Versuch merken
            store.Replace(store.Show);
        }
        await wing.ConnectAsync(req.Ip.Trim());
        await engine.RefreshDcasAsync();
        return Results.Ok(new { info = wing.Info });
    }
    catch (Exception e)
    {
        // Diagnose gleich mitschreiben: im Netz der Wing gibt es oft kein Internet
        try
        {
            var (report, file) = await DiagnoseAsync(req.Ip);
            var verdict = report[(report.IndexOf("Einschätzung:") + "Einschätzung:".Length)..].Trim();
            var nl = Environment.NewLine;
            return Results.Problem($"{e.Message}{nl}{nl}Diagnose: {verdict}{nl}{nl}Bericht gespeichert unter: {file}", statusCode: 502);
        }
        catch { return Results.Problem(e.Message, statusCode: 502); }
    }
});
// Testmodus: Simulator starten und sich sofort damit verbinden
app.MapPost("/api/sim/start", async () =>
{
    try
    {
        int simPort = int.TryParse(Environment.GetEnvironmentVariable("WINGSCENES_SIM_PORT"), out var sp) ? sp : WingClient.Port;
        sim.Start(simPort);
        await wing.ConnectAsync("127.0.0.1", simPort);
        await engine.RefreshDcasAsync();
        return Results.Ok(new { info = wing.Info });
    }
    catch (System.Net.Sockets.SocketException)
    {
        return Results.Problem("Port 2223 ist belegt (läuft schon ein Simulator oder eine andere Wing-Software?)", statusCode: 409);
    }
    catch (Exception e) { sim.Stop(); return Results.Problem(e.Message, statusCode: 502); }
});
app.MapPost("/api/sim/stop", () => { wing.Disconnect(); sim.Stop(); return Results.Ok(); });
app.MapPost("/api/sim/press/{dir}", async (string dir) =>
{
    int mg = dir == "next" ? store.Show.Settings.NextMuteGroup : store.Show.Settings.PrevMuteGroup;
    return await sim.PressAsync(mg) ? Results.Ok() : Results.Problem("Simulator läuft nicht oder ist nicht verbunden", statusCode: 409);
});
// Wing-Suche und Verbindungsdiagnose (funktionieren ohne Internet)
app.MapGet("/api/discover", () => WingDiagnostics.DiscoverAsync(store.Show.Settings.WingIp));
app.MapPost("/api/diagnose", async (ConnectRequest req) =>
{
    var (report, file) = await DiagnoseAsync(req.Ip);
    return new { report, file };
});
app.MapPost("/api/disconnect", () => { wing.Disconnect(); return Results.Ok(); });

app.MapPost("/api/scene/{index:int}/apply", async (int index) =>
{
    try { await engine.ApplySceneAsync(index); return Results.Ok(); }
    catch (Exception e) { return Results.Problem(e.Message, statusCode: 502); }
});
app.MapPost("/api/next", async () => { try { await engine.StepAsync(+1); return Results.Ok(); } catch (Exception e) { return Results.Problem(e.Message, statusCode: 502); } });
app.MapPost("/api/prev", async () => { try { await engine.StepAsync(-1); return Results.Ok(); } catch (Exception e) { return Results.Problem(e.Message, statusCode: 502); } });
app.MapPost("/api/reset", () => { engine.ResetAssignment(); return Results.Ok(); });
app.MapPost("/api/buttons/setup", async () => { try { await engine.SetupButtonsAsync(); return Results.Ok(); } catch (Exception e) { return Results.Problem(e.Message, statusCode: 502); } });

var url = "http://localhost:5080";
Console.WriteLine($"Wing Szenen läuft: {url}  (Fenster offen lassen, Strg+C beendet)");
try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
try { app.Run(); }
catch (Exception e) { Console.WriteLine("FEHLER: " + e.Message); Console.WriteLine("Taste drücken zum Beenden …"); Console.ReadKey(); }

record ConnectRequest(string Ip);
