using System.Globalization;
using System.Text.Json.Serialization;
using GenerativeModeling;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args is ["cutaway", ..]) return Bake.Run(args);
if (args is ["exchanger", ..]) return Bake.ExchangerGrid(args);
if (args is ["grade", ..]) return GradedGyroid.Export(args);

if (args is ["export" or "sweep", ..])
{
    if (args.Length > 2 || (args.Length == 2 && !Design.Presets.ContainsKey(args[1])))
    {
        Console.Error.WriteLine("Usage: dotnet run -- (export|sweep) [fork|swirl|crown]");
        return 1;
    }
    if (args[0] == "sweep")
    {
        var baseline = Design.Presets[args.Length == 2 ? args[1] : "swirl"];
        Console.WriteLine("outlets,inlet_mm,outlet_mm,radius_mm,height_mm,twist_deg,wall_mm,volume_cm3");
        for (int n = 2; n <= 8; n++)
        {
            var d = baseline with { Outlets = n };
            float volume = Manifold.Generate(d, View.Body, 0.3f);
            Console.WriteLine($"{n},{d.Inlet},{d.OutletDiameter:F2},{d.Spread},{d.Height},{d.Twist},{d.Wall},{volume:F2}");
        }
        return 0;
    }

    Directory.CreateDirectory("out");
    foreach (var (name, design) in Design.Presets)
    {
        if (args.Length == 2 && args[1] != name) continue;
        var path = Path.Combine("out", $"{name}.stl");
        float volume = Manifold.Generate(design, View.Body, 0.3f, path);
        Console.WriteLine($"{path}   {design.Outlets} × Ø{design.OutletDiameter:F2} mm   {volume:F1} cm³");
    }
    return 0;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/presets", () => Design.Presets);
// Limit peak memory and keep a single native kernel active at a time.
using var gate = new SemaphoreSlim(1);
app.MapPost("/model", (Request input, HttpContext ctx) =>
    input.Design is null ? Task.FromResult<IResult>(Results.BadRequest("Missing design.")) :
        Build(ctx, path => Manifold.Generate(input.Design, input.View, input.Pitch, path)));
app.MapPost("/topology", (Topology input, HttpContext ctx) => Build(ctx, input.Generate));
app.Run($"http://127.0.0.1:{builder.Configuration.GetValue("port", 5188)}");
return 0;

async Task<IResult> Build(HttpContext ctx, Func<string, float> generate)
{
    if (!await gate.WaitAsync(0)) return Results.Conflict("Generator busy. Try again in a moment.");
    string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.stl");
    bool streaming = false;
    try
    {
        float volume = generate(path);
        ctx.Response.Headers["X-Volume-Cm3"] = volume.ToString("F2");
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        streaming = true;
        return Results.Stream(stream, "model/stl");
    }
    catch (ArgumentException e)
    {
        return Results.BadRequest(e.Message);
    }
    finally
    {
        gate.Release();
        if (!streaming) File.Delete(path);
    }
}

record Request(Design Design, View View, float Pitch);
