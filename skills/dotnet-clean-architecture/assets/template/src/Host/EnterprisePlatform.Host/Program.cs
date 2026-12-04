using EnterprisePlatform.Host.Bootstrap;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddPlatformServices();

WebApplication app = builder.Build();

app.UsePlatformMiddleware();
app.MapPlatformEndpoints();

app.Run();
