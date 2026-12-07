using System.Reflection;
using System.Reflection.Metadata;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Hot Reload finds the library's handler by reflection, so the library still compiles when the attribute goes or the
/// method's name or parameter changes. This finds and calls it the way Hot Reload does.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public class HotReloadRegistrationTests
{
	[Fact]
	public void Hot_reload_finds_the_registered_handler_and_clears_the_catalogs()
	{
		var before = TrackedFieldCatalog.For(typeof(ReloadedComponent));
		Assert.Same(before, TrackedFieldCatalog.For(typeof(ReloadedComponent)));

		var clearCacheMethods = typeof(TrackedFieldCatalog)
			.Assembly.GetCustomAttributes<MetadataUpdateHandlerAttribute>()
			.Select(handler => FindClearCache(handler.HandlerType))
			.OfType<MethodInfo>()
			.ToList();
		Assert.NotEmpty(clearCacheMethods);
		foreach (var clearCache in clearCacheMethods)
			clearCache.Invoke(null, [new[] { typeof(ReloadedComponent) }]);

		Assert.NotSame(before, TrackedFieldCatalog.For(typeof(ReloadedComponent)));
	}

	private static MethodInfo? FindClearCache(Type handlerType) =>
		handlerType.GetMethod("ClearCache", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(Type[])]);

	private sealed class ReloadedComponent : ComponentBase;
}
