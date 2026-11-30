using Jellyfin.Plugin.RetroTv.Catalog;
using Jellyfin.Plugin.RetroTv.Guide;
using Jellyfin.Plugin.RetroTv.Guide.Themes;
using Jellyfin.Plugin.RetroTv.Weather;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.RetroTv;

public class PluginServiceRegistrator : IPluginServiceRegistrator
{
	public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
	{
		serviceCollection.AddHttpClient<InternetArchiveClient>();
		serviceCollection.AddHttpClient<OpenMeteoClient>();
		serviceCollection.AddSingleton<CatalogBuildState>();
		serviceCollection.AddTransient<RetroTvCatalogBuilder>();
		serviceCollection.AddSingleton<ThemeService>();
		serviceCollection.AddSingleton<WeatherChannel>();
		serviceCollection.AddSingleton<GuideService>();
	}
}
