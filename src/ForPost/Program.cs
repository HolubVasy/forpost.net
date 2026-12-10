using ForPost.Composition;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddForPost();

var app = builder.Build();
app.UseForPost();
app.Run();

/// <summary>
/// Entry point marker, used by WebApplicationFactory in the tests.
/// </summary>
public partial class Program;
