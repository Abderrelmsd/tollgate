using Tollgate.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddTollgateWeb(builder.Configuration);

var app = builder.Build();
app.UseTollgateWeb();
app.Run();
