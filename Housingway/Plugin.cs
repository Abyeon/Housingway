using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Interface.Windowing;
using Housingway.Config;
using Housingway.Interface.Windows;
using Housingway.Profiles;
using Housingway.Utils;
using Pictomancy;

namespace Housingway;

public sealed class Plugin : IAsyncDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; set; } = null!;

    private static Scene Scene { get; set; } = null!;
    private static HousingService HousingService { get; set; } = null!;

    public static Configuration Configuration
    {
        get
        {
            if (ProfileManager.Profile is { } profile)
            {
                return profile.Config;
            }

            return field;
        }
        private set;
    } = null!;

    public static TweakManager TweakManager { get; set; } = null!;
    public static DynamisIpc DynamisIpc { get; private set; } = null!;
    private static ProfileManager ProfileManager { get; set; } = null!;

    private const string CommandName = "/housingway";

    public readonly WindowSystem WindowSystem = new("Housingway");
    internal static ConfigWindow ConfigWindow { get; set; } = null!;
    internal static ProfileWindow ProfileWindow { get; set; } = null!;
    internal static Overlay Overlay { get; private set; } = null!;

    public PctContext PctContext { get; private set; } = null!;
    
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        PluginInterface.Create<Service>();

        InteropGenerator.Runtime.Resolver.GetInstance.Setup(
            Service.SigScanner.SearchBase,
            Service.DataManager.GameData.Repositories["ffxiv"].Version,
            new FileInfo(Path.Join(PluginInterface.ConfigDirectory.FullName, "SigCache.json")));
        
        FFXIVClientStructs.Interop.Generated.Addresses.Register();
        InteropGenerator.Runtime.Resolver.GetInstance.Resolve();
        
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        
        ProfileManager = new ProfileManager();

        PctContext = PctService.Initialize(PluginInterface, new PctOptions()
        {
            EnableDxRenderer = true,
            EnableKtkOutput = false,
            EnableVfxRenderer = false,
            MaxTriangleVertices = 100000
        });
        
        Scene = new Scene();
        Overlay = new Overlay();
        
        WindowSystem.AddWindow(Overlay);
        
        DynamisIpc = new DynamisIpc(PluginInterface);
        TweakManager = new TweakManager();
        HousingService = new HousingService();
        
        await TweakManager.LoadTweaks();
        
        ConfigWindow = new ConfigWindow();
        ProfileWindow = new ProfileWindow();
        WindowSystem.AddWindow(ConfigWindow);
        WindowSystem.AddWindow(ProfileWindow);
        
        await ProfileManager.LoadAsync();
        Overlay.IsOpen = HousingService.InHousingArea;
        
        Service.CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Show the Housingway config window."
        });
        
        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleConfigUi;
    }

    private static void OnCommand(string command, string args) => ConfigWindow.Toggle();

    public static void ToggleConfigUi() => ConfigWindow.Toggle();

    public async ValueTask DisposeAsync()
    {
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleConfigUi;
        
        WindowSystem.RemoveAllWindows();

        ConfigWindow.Dispose();
        Overlay.Dispose();

        Service.CommandManager.RemoveHandler(CommandName);
        
        await ProfileManager.DisposeAsync();
        await TweakManager.DisposeAsync();
        
        HousingService.Dispose();
        Scene.Dispose();
        
        PctContext.Dispose();
    }
}
