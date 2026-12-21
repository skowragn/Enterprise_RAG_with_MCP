using Agents.Domain.Infrastructure;
using Agents.Domain.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using RAG_API.Agents;
using RAG_API.Infrastructure;
using RAG_API.Services;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Foundry and MCP/RAG configuration
builder.Services.Configure<FoundryOptions>(builder.Configuration.GetSection(FoundryOptions.Section));

// Authentication and Authorization
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
       .AddJwtBearer(); 
builder.Services.AddAuthorization();

// AI Services
builder.Services.AddSingleton<FoundryClients>();
builder.Services.AddScoped<McpClientFactory>();

builder.Services.AddScoped<RagAgents>();
builder.Services.AddScoped<ImageAgent>();
builder.Services.AddScoped<AnswerService>();
builder.Services.AddScoped<ImageAnswers>(); 
builder.Services.AddSingleton<Sse>();

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddHttpClient("McpTransport", client =>
{
    var baseUrl = builder.Configuration["McpServer:BaseUrl"] ?? "https://localhost:7086";
    client.BaseAddress = new Uri(baseUrl);
})
.AddStandardResilienceHandler(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);
    options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("RAG_API")
               .WithTheme(ScalarTheme.Purple)
               .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);
    });
}

app.UseHttpsRedirection();
app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

// Scalar: https://localhost:7079/scalar