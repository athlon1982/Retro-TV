using System;
using System.Collections.Generic;
using System.Globalization;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.RetroTv;

public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
	public static readonly Guid PluginGuid = new Guid("25eef671-4023-4c23-badb-6c051fa0620f");

	public static Plugin? Instance { get; private set; }

	public override string Name => "Retro TV";

	public override string Description => "Turns the Internet Archive into a retro-video library and live channels inside Jellyfin.";

	public override Guid Id => PluginGuid;

	public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
		: base(applicationPaths, xmlSerializer)
	{
		Instance = this;
	}

	public IEnumerable<PluginPageInfo> GetPages()
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Expected Obj, but got Unknown
		return new PluginPageInfo[1]
		{
			new PluginPageInfo
			{
				Name = ((BasePlugin)this).Name,
				EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", ((object)this).GetType().Assembly.GetName().Name)
			}
		};
	}
}
