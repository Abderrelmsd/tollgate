using Tollgate.Gateway;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddTollgateGateway(builder.Configuration);

var app = builder.Build();
app.UseTollgateGateway();
app.Run();
