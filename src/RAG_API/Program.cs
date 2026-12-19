using RAG_API.Infrastructure;
using RAG_API.Agents;
using RAG_API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Agents.Domain.Options;
using Agents.Domain.Infrastructure;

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
}

app.UseHttpsRedirection();
app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();