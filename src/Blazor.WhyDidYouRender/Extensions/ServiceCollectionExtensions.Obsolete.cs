using Microsoft.JSInterop;

namespace Blazor.WhyDidYouRender.Extensions;

// v3's setup calls. AddWhyDidYouRender does all of it in v4, so these do nothing. Removed in 5.0.
public static partial class ServiceCollectionExtensions
{
	/// <summary>Does nothing: <see cref="AddWhyDidYouRender(Microsoft.Extensions.DependencyInjection.IServiceCollection)"/> sets up browser output in v4.</summary>
	/// <param name="serviceProvider">Not used.</param>
	/// <param name="jsRuntime">Not used.</param>
	/// <returns>A completed task.</returns>
	[Obsolete(ObsoleteMessages.InitializeCalls)]
	public static Task InitializeWhyDidYouRenderAsync(this IServiceProvider serviceProvider, IJSRuntime jsRuntime) => Task.CompletedTask;

	/// <summary>Does nothing: <see cref="AddWhyDidYouRender(Microsoft.Extensions.DependencyInjection.IServiceCollection)"/> sets everything up in v4.</summary>
	/// <param name="serviceProvider">Not used.</param>
	[Obsolete(ObsoleteMessages.InitializeCalls)]
	public static void InitializeSSRServices(this IServiceProvider serviceProvider) { }

	/// <summary>Does nothing: <see cref="AddWhyDidYouRender(Microsoft.Extensions.DependencyInjection.IServiceCollection)"/> sets everything up in v4.</summary>
	/// <param name="serviceProvider">Not used.</param>
	/// <param name="jsRuntime">Not used.</param>
	/// <returns>A completed task.</returns>
	[Obsolete(ObsoleteMessages.InitializeCalls)]
	public static Task InitializeWasmAsync(this IServiceProvider serviceProvider, IJSRuntime jsRuntime) => Task.CompletedTask;

	/// <summary>Does nothing: <see cref="AddWhyDidYouRender(Microsoft.Extensions.DependencyInjection.IServiceCollection)"/> sets everything up in v4.</summary>
	/// <param name="serviceProvider">Not used.</param>
	/// <returns>A completed task.</returns>
	[Obsolete(ObsoleteMessages.InitializeCalls)]
	public static Task InitializeServerAsync(this IServiceProvider serviceProvider) => Task.CompletedTask;

	/// <summary>Does nothing: <see cref="AddWhyDidYouRender(Microsoft.Extensions.DependencyInjection.IServiceCollection)"/> sets everything up in v4.</summary>
	/// <param name="serviceProvider">Not used.</param>
	/// <param name="jsRuntime">Not used.</param>
	/// <returns>A completed task.</returns>
	[Obsolete(ObsoleteMessages.InitializeCalls)]
	public static Task InitializeAsync(this IServiceProvider serviceProvider, IJSRuntime? jsRuntime = null) => Task.CompletedTask;
}
