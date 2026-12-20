using Microsoft.Identity.Web;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Agents.Domain.Options;
using Agents.Domain.Infrastructure;
using Knowledge_MCP_Server.Infrastructure;
using Knowledge_MCP_Server.Services;
using Knowledge_MCP_Server.Options;


var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<FoundryOptions>(builder.Configuration.GetSection(FoundryOptions.Section));
builder.Services.Configure<SearchServiceOptions>(builder.Configuration.GetSection(SearchServiceOptions.Section)); 
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.Section));   

// Microsoft Entra ID configuration 
//builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    // .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"));
 //builder.Services.AddAuthorization();

// Infrastruktura Azure (Search, Blob Storage, Foundry)
builder.Services.AddSingleton<FoundryClients>();
builder.Services.AddSingleton<BlobStore>();
builder.Services.AddSingleton<SearchIndexes>();
builder.Services.AddSingleton<KnowledgeSearch>();
builder.Services.AddHostedService<SearchInitializer>();
builder.Services.AddScoped<UserContext>();

// Services and MCP Tools
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<KnowledgeBaseService>();
builder.Services.AddScoped<ImageKnowledge>();
builder.Services.AddScoped<KnowledgeTools>();
builder.Services.AddScoped<ImageTools>();

//for DocumentsController
builder.Services.AddControllers();

// MCP via HTTP registartion
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithToolsFromAssembly();

var app = builder.Build();

// app.UseAuthentication();
// app.UseAuthorization();

app.MapControllers();

app.MapMcp("/mcp");//.RequireAuthorization();

app.Run();
