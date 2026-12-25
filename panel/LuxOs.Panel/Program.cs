// Lux OS panel
//
// The admin panel of the appliance, on the home network only and without a login: until the first setup is complete
// it runs the setup, which names the appliance, sets its network, its layout, its music, its media server and the
// graphics card of LuxDSP, or restores a backup; then it installs, uninstalls and updates the services of the catalog
// through the Docker Engine of the host and systemd, looks after the archives, the disks and the sources of music, the
// remote access to LuxDSP and the backups, updates Lux OS from its releases or from a bundle uploaded from a computer,
// and shows the statistics, the alerts and the SSH access for assistance. With the arguments
// "replace <container> <image>" it is instead the short-lived container that puts a new version of the panel in place
// of the running one. On a Raspberry Pi, where the appliance runs LuxPlayer alone, the panel is a program of the system: it
// has the name, the network, the sound card, LuxPlayer and Lux OS, and nothing of the containers and of the music

using System.Globalization;
using LuxOs.Panel;
using LuxOs.Panel.Components;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Interface;
using LuxOs.Panel.Setup;
using LuxOs.Panel.SystemImage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;

if (args is [PanelUpdate.ReplaceCommand, string container, string image])
{
    IOptions<PanelOptions> defaults = Options.Create(new PanelOptions());
    using DockerHost docker = new DockerHost(defaults);
    await new PanelUpdate(docker, new ContainerServices(docker), defaults).ReplaceAsync(container, image, CancellationToken.None);
    return 0;
}

// The files of the interface are found next to the executable, whatever the working directory
WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseStaticWebAssets();
IConfigurationSection section = builder.Configuration.GetSection(PanelOptions.Section);
PanelOptions settings = section.Get<PanelOptions>() ?? new PanelOptions();
builder.Services.Configure<PanelOptions>(section);
// The folders are handed to Docker, which takes absolute paths only
builder.Services.PostConfigure<PanelOptions>(options =>
{
    options.DataRoot = Path.GetFullPath(options.DataRoot);
    options.MusicPath = Path.GetFullPath(options.MusicPath);
});
// The time zone of the media servers and of the pages is the one of the appliance once the first setup set it
builder.Services.PostConfigure<PanelOptions>(options =>
{
    if (new ApplianceStore(Options.Create(options)).Current.TimeZone is string zone)
    {
        options.TimeZone = zone;
        HostClock.Follow(zone);
    }
});

// The keys that protect the circuits and the forms stay in the data of the panel, so a new container of the panel reads
// what the previous one wrote
builder.Services.AddDataProtection()
    .SetApplicationName("luxos-panel")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(Path.GetFullPath(settings.DataRoot), "panel", "keys")));

// The pages, in English or Italian as the browser prefers
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    CultureInfo[] cultures = [new CultureInfo("en"), new CultureInfo("it")];
    options.DefaultRequestCulture = new RequestCulture("en");
    options.SupportedCultures = cultures;
    options.SupportedUICultures = cultures;
    options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
});
builder.Services.AddScoped<PageScript>();
builder.Services.AddScoped<ThemeChoice>();
builder.Services.AddScoped<Toasts>();

PanelServices.Add(builder.Services, settings.PlayerOnly, builder.Environment.IsDevelopment() && !OperatingSystem.IsLinux());

WebApplication app = builder.Build();
app.UseRequestLocalization();
app.UseAntiforgery();
app.MapStaticAssets();
BundleUploadEndpoints.Map(app);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
await app.RunAsync();
return 0;
