// Lux OS installer
//
// The page of the installation stick: it lists the disks of the machine, wipes the one chosen after a confirmation,
// installs Lux OS on it with the network of the stick, and asks to restart without the stick. With the arguments
// "network <folder>" it instead writes the network of the stick into the folder as NetworkManager connections, which
// the stick itself joins at every start

using System.Globalization;
using LuxOs.Installer.Boot;
using LuxOs.Installer.Commands;
using LuxOs.Installer.Components;
using LuxOs.Installer.Configuration;
using LuxOs.Installer.Disks;
using LuxOs.Installer.Installation;
using LuxOs.Installer.Interface;
using LuxOs.Installer.Machine;
using LuxOs.Installer.Network;
using LuxOs.Installer.Partitioning;
using LuxOs.Installer.SystemImage;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;

if (args is ["network", string connections] && OperatingSystem.IsLinux())
{
    try
    {
        foreach (Keyfile keyfile in NetworkFile.Read(new InstallerOptions().NetworkFile).Keyfiles())
            await keyfile.WriteAsync(connections, CancellationToken.None);
        return 0;
    }
    catch (NetworkFileException error)
    {
        await Console.Error.WriteLineAsync(error.Message);
        return 1;
    }
}

// The files of the interface are found next to the executable, whatever the working directory
WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseStaticWebAssets();
builder.Services.Configure<InstallerOptions>(builder.Configuration.GetSection(InstallerOptions.Section));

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

// The disks and the installation
builder.Services.AddSingleton<ICommandRunner, CommandRunner>();
builder.Services.AddSingleton(services => new PartitionLayout(services.GetRequiredService<IOptions<InstallerOptions>>().Value.MinimumDiskBytes));
builder.Services.AddSingleton<DiskInventory>();
builder.Services.AddSingleton<InstallationBoard>();
if (builder.Environment.IsDevelopment())
{
    // A development run shows sample disks and rehearses the installation without touching them
    builder.Services.AddSingleton<IBlockDeviceSource>(new SampleBlockDevices(Path.Combine(AppContext.BaseDirectory, "Development", "lsblk.json")));
    builder.Services.AddSingleton<IInstaller, RehearsalInstaller>();
    builder.Services.AddSingleton<IMachine, RehearsalMachine>();
}
else if (OperatingSystem.IsLinux())
{
    builder.Services.AddSingleton<IBlockDeviceSource, LsblkBlockDevices>();
    builder.Services.AddSingleton<ISystemImage>(services =>
    {
        InstallerOptions options = services.GetRequiredService<IOptions<InstallerOptions>>().Value;
        return new RawSlotImage(options.SlotImage, options.GrubConfig, services.GetRequiredService<ICommandRunner>());
    });
    builder.Services.AddSingleton<GrubBootloader>();
    builder.Services.AddSingleton<IInstaller, LinuxInstaller>();
    builder.Services.AddSingleton<IMachine, SystemdMachine>();
}
else
{
    throw new PlatformNotSupportedException("The installer runs on the Linux of the stick");
}

WebApplication app = builder.Build();
app.UseRequestLocalization();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
await app.RunAsync();
return 0;
