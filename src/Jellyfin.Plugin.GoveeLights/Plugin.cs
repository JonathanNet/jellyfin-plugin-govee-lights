using Jellyfin.Plugin.GoveeLights.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.GoveeLights;

/// <summary>
/// The Govee Lights plugin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// The stable plugin id. Keep this in sync with build.yaml and configPage.html.
    /// </summary>
    public static readonly Guid PluginId = Guid.Parse("6f1c1a2e-4b0d-45c8-9e57-3e2d8a7b9c10");

    /// <summary>
    /// The configuration page name used by Jellyfin's dashboard.
    /// </summary>
    public const string PageName = "GoveeLights";

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Govee Lights";

    /// <inheritdoc />
public override string Description => "Controls Govee lights over LAN while a selected Jellyfin user is playing, with optional Govee Cloud actions. LAN rules can dim, set color, set color temperature, activate local scenes, or turn off during an optional time-of-day window; each rule can be tested from the configuration page. Time windows can use a selected IANA time zone, with server local time as the default. Rule state is read fresh before a rule is applied. The optional official Govee API adds cloud main/background/fan power, Govee Home scenes, and color temperature; cloud color-temperature and scene rules also respect a reported off main light. The GoveeLights entry in the admin sidebar under Plugins opens the configuration page directly. LAN is the default and requires no API key.";

    /// <inheritdoc />
    public override Guid Id => PluginId;

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = PageName,
                DisplayName = "GoveeLights",
                EmbeddedResourcePath = $"{GetType().Namespace}.Configuration.configPage.html",
                EnableInMainMenu = true,
                MenuIcon = "lightbulb"
            }
        ];
    }
}
