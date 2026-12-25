//var builder = WebApplication.CreateBuilder(args);

//// Add services to the container.
//builder.Services.AddControllersWithViews();

//var app = builder.Build();

//// Configure the HTTP request pipeline.
//if (!app.Environment.IsDevelopment())
//{
//    app.UseExceptionHandler("/Home/Error");
//    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
//    app.UseHsts();
//}

//app.UseHttpsRedirection();
//app.UseStaticFiles();

//app.UseRouting();

//app.UseAuthorization();

//app.MapControllerRoute(
//    name: "default",
//    pattern: "{controller=Home}/{action=Index}/{id?}");

//app.Run();
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<AudioSeparatorApp.Services.AudioSeparationService>();
builder.Services.AddScoped<AudioSeparatorApp.Services.AudioAnalysisService>();
builder.Services.AddSingleton<AudioSeparatorApp.Services.AudioSettingsStore>();
builder.Services.AddHttpClient<AudioSeparatorApp.Services.LrclibLyricsService>(client =>
{
    client.BaseAddress = new Uri("https://lrclib.net/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("AudioSeparatorApp/1.0");
});

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Audio}/{action=BuscarMusica}/{id?}");

await app.StartAsync();
var address = app.Services.GetRequiredService<IServer>()
    .Features.Get<IServerAddressesFeature>()?.Addresses
    .FirstOrDefault(url => url.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase));
if (address is null)
{
    throw new InvalidOperationException("Não foi possível iniciar o servidor local do aplicativo.");
}

try
{
    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address) { UseShellExecute = true });
}
catch (System.ComponentModel.Win32Exception ex)
{
    app.Logger.LogWarning(ex, "Não foi possível abrir o navegador automaticamente. Abra {Address} manualmente.", address);
}

await app.WaitForShutdownAsync();
