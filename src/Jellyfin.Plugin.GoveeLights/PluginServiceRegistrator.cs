using Jellyfin.Plugin.GoveeLights.Govee;
using Jellyfin.Plugin.GoveeLights.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.GoveeLights;

/// <summary>
/// Registers the plugin's services with Jellyfin's dependency injection container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        // The UDP listener must be started before the playback service starts querying it.
        serviceCollection.AddSingleton<GoveeLanClient>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<GoveeLanClient>());

        serviceCollection.AddSingleton<GoveeCloudClient>();

        serviceCollection.AddSingleton<GoveePlaybackService>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<GoveePlaybackService>());

        serviceCollection.AddSingleton<GoveeCloudPlaybackService>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<GoveeCloudPlaybackService>());
    }
}
