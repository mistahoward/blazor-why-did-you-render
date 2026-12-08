using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Under Native AOT, reflection can't see the fields that code uses, so a render that shows a change would look avoidable.
/// These tests tell the options holder that fields are hidden, since the tests themselves never run that way.
/// </summary>
public class HiddenFieldsTests
{
	private const int FieldsHiddenEventId = 1107;

	private readonly IConfigurationRoot _configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

	[Fact]
	public async Task Components_render_untracked_and_one_warning_says_why()
	{
		await using var bunit = new BunitContext();
		Register(bunit.Services);

		var cut = bunit.Render<Counter>();
		await cut.InvokeAsync(cut.Instance.Increment);
		bunit.Render<Counter>();

		cut.MarkupMatches("1");
		var entry = Assert.Single(EntriesOf(bunit.Services));
		Assert.Equal((FieldsHiddenEventId, LogLevel.Warning, "Blazor.WhyDidYouRender"), (entry.Id.Id, entry.Level, entry.Category));
		Assert.Contains("Native AOT", entry.Message);
	}

	[Fact]
	public async Task A_server_starts_and_a_reload_neither_turns_tracking_on_nor_repeats_the_warning()
	{
		await using var provider = await StartServerAsync();
		Assert.False(IsTracking(provider));

		Reload("Verbosity", "Verbose");
		Reload("Enabled", "false");
		Reload("Enabled", "true");

		Assert.False(IsTracking(provider));
		Assert.Equal(FieldsHiddenEventId, Assert.Single(EntriesOf(provider)).Id.Id);
	}

	[Fact]
	public async Task The_warning_waits_until_the_settings_turn_tracking_on()
	{
		_configuration["Enabled"] = "false";
		await using var provider = await StartServerAsync();
		Assert.Empty(EntriesOf(provider));

		Reload("Enabled", "true");

		Assert.False(IsTracking(provider));
		Assert.Equal(FieldsHiddenEventId, Assert.Single(EntriesOf(provider)).Id.Id);
	}

	/// <summary>The check itself is asked too, because where there's dynamic code, as here, the property never gets to it.</summary>
	[Fact]
	public void Fields_are_visible_in_a_normal_run()
	{
		Assert.False(FieldVisibility.IsAChangedObjectCalledImmutable());
		Assert.False(FieldVisibility.AreFieldsHidden);
	}

	[Fact]
	public void Fields_count_as_hidden_when_looking_for_them_throws() =>
		Assert.True(FieldVisibility.IsTrueOrThrows(() => throw new NotSupportedException()));

	private void Register(IServiceCollection services)
	{
		services.AddFakeLogging();
		services.AddWhyDidYouRender(_configuration);
		services.AddSingleton(p => new WhyDidYouRenderOptionsHolder(
			p.GetRequiredService<IOptionsFactory<WhyDidYouRenderConfig>>(),
			p.GetServices<IOptionsChangeTokenSource<WhyDidYouRenderConfig>>(),
			p.GetRequiredService<ILoggerFactory>(),
			areFieldsHidden: true
		));
	}

	private async Task<ServiceProvider> StartServerAsync()
	{
		var services = new ServiceCollection();
		Register(services);
		var provider = services.BuildServiceProvider();
		await provider.GetServices<IHostedService>().OfType<StartupValidation>().Single().StartAsync(default);
		return provider;
	}

	private void Reload(string setting, string value)
	{
		_configuration[setting] = value;
		_configuration.Reload();
	}

	private static bool IsTracking(IServiceProvider services) =>
		services.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current.Enabled;

	/// <summary>Everything the library logged, renders included, except that a session started.</summary>
	private static IEnumerable<FakeLogRecord> EntriesOf(IServiceProvider services) =>
		services
			.GetFakeLogCollector()
			.GetSnapshot()
			.Where(r => r.Category!.StartsWith("Blazor.WhyDidYouRender", StringComparison.Ordinal) && r.Level > LogLevel.Debug);

	private sealed class Counter : TrackedComponentBase
	{
		private int _count;

		public void Increment()
		{
			_count++;
			StateHasChanged();
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _count);
	}
}
