using System.Reflection;
using System.Text.Json.Serialization;
using LoadTester.Api.Clients;
using LoadTester.Api.Hubs;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Orchestrators;
using LoadTester.Api.Services;
using LoadTester.Api.Services.Auth;
using LoadTester.Api.Services.Reports;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LoadTesterOptions>(builder.Configuration.GetSection(LoadTesterOptions.SectionName));
var options = builder.Configuration.GetSection(LoadTesterOptions.SectionName).Get<LoadTesterOptions>() ?? new();

// Controllers
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// Orchestrators
builder.Services.AddScoped<ILoadTestOrchestrator, LoadTestOrchestrator>();
builder.Services.AddScoped<IPreviewOrchestrator, PreviewOrchestrator>();
builder.Services.AddScoped<IReportOrchestrator, ReportOrchestrator>();

// Services
builder.Services.AddSingleton<IRequestBuilderService, RequestBuilderService>();
builder.Services.AddSingleton<IGuardrailService, GuardrailService>();
builder.Services.AddSingleton<IAuthService, AuthService>();
builder.Services.AddSingleton<ILoadTestService, LoadTestService>();
builder.Services.AddSingleton<IPreviewService, PreviewService>();
builder.Services.AddSingleton<IReportService, ReportService>();
builder.Services.AddSingleton<IRunRegistry, RunRegistry>();
builder.Services.AddSingleton<IRunNotifier, SignalRRunNotifier>();

// Clients
builder.Services.AddSingleton<IHttpApiClientFactory, HttpApiClientFactory>();

// Live updates
builder.Services
    .AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// CORS: the UI may be served elsewhere (e.g. GitHub Pages)
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(options.CorsOrigins.ToArray())
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()
    .WithExposedHeaders("Content-Disposition")));

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new() { Title = "API Load Tester", Version = "v1", Description = "Configure and run HTTP load tests, watch live metrics, download reports." });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) o.IncludeXmlComments(xml);
});

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler();
app.UseCors();

app.UseSwagger();
app.UseSwaggerUI(o =>
{
    o.SwaggerEndpoint("/swagger/v1/swagger.json", "API Load Tester v1");
    o.DocumentTitle = "API Load Tester";
});

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapHealthChecks("/health");
app.MapControllers();
app.MapHub<RunsHub>("/hubs/runs");

// Stop active runs cleanly on shutdown.
app.Lifetime.ApplicationStopping.Register(() =>
    app.Services.GetRequiredService<ILoadTestService>().StopAllAsync().GetAwaiter().GetResult());

app.Run();

public partial class Program;
