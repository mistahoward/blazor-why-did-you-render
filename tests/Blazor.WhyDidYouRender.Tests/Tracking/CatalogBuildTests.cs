using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// When a component type's catalog is built, which is all the reflection over it there is, and what happens when that
/// fails. Each test has a component type of its own, so no other test can have built its catalog, and they run on their
/// own, so no Hot Reload test can have cleared it.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public class CatalogBuildTests
{
	[Fact]
	public async Task Nothing_is_read_from_a_component_type_with_nothing_registered()
	{
		using var bunit = new BunitContext();

		var cut = bunit.Render<Counter<NothingRegistered>>();
		await cut.InvokeAsync(cut.Instance.Refresh);

		cut.MarkupMatches("2");
		Assert.False(IsCatalogBuiltFor(cut.Instance));
	}

	[Fact]
	public Task Nothing_is_read_from_a_component_type_until_tracking_is_turned_on() =>
		AssertBuiltOnceItIsTracked<TurnedOff>(TestTrackingOptions.Default with { Enabled = false });

	[Fact]
	public Task Nothing_is_read_from_a_component_type_until_the_filter_lets_it_through() =>
		AssertBuiltOnceItIsTracked<FilteredOut>(TestTrackingOptions.Default with { Components = new(null, ["Counter*"]) });

	[Fact]
	public async Task A_component_whose_fields_cannot_be_read_renders_untracked_and_that_is_logged_once()
	{
		var component = DefineComponentWithAMissingFieldType("Unreadable");
		var (loggerFactory, logs) = CollectedLogs.Create();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Console);
		bunit.Services.AddSingleton(loggerFactory);

		await AssertRendersTwice(bunit, component);
		await AssertRendersTwice(bunit, component);

		var failure = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1100);
		Assert.Equal(
			"WhyDidYouRender hit a failure (Setup) while tracking an instance of Unreadable. That instance is no longer tracked.",
			failure.Message
		);
		Assert.IsType<TypeLoadException>(failure.Exception);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Category == LogCategories.Renders);
	}

	[Fact]
	public async Task A_component_whose_fields_cannot_be_read_renders_with_nothing_registered()
	{
		using var bunit = new BunitContext();

		await AssertRendersTwice(bunit, DefineComponentWithAMissingFieldType("UnreadableAndUnregistered"));
	}

	[Fact]
	public void Printing_a_filtered_out_component_a_tracked_one_is_passed_builds_no_catalog_for_it()
	{
		var (loggerFactory, logs) = CollectedLogs.Create();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender(config =>
		{
			config.Output = TrackingOutput.Console;
			config.Verbosity = TrackingVerbosity.Verbose;
			config.ExcludeComponents = [nameof(FilteredOutLayout)];
		});
		bunit.Services.AddSingleton(loggerFactory);

		var layout = bunit.Render<FilteredOutLayout>().Instance;

		var render = Assert.Single(logs.GetSnapshot(), r => r.Category == LogCategories.Renders);
		Assert.Contains("Layout: null → (FilteredOutLayout)", render.Message);
		Assert.Contains("LayoutType: null → FilteredOutLayout", render.Message);
		Assert.False(IsCatalogBuiltFor(layout));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void The_first_tracked_render_says_what_asked_for_it(bool trackParameterChanges)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(
			TestTrackingOptions.Default with
			{
				TrackParameterChanges = trackParameterChanges,
			}
		);
		using var _ = bunit;

		bunit.Render<Counter<TrackedFromTheStart>>();

		Assert.True(Assert.Single(tracking.EventsFor<Counter<TrackedFromTheStart>>()).Triggers.ParametersSet);
	}

	[Fact]
	public async Task The_render_that_builds_the_catalog_says_what_asked_for_it()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { Enabled = false });
		using var _ = bunit;
		var cut = bunit.Render<Counter<TurnedOnLater>>();

		tracking.Options = TestTrackingOptions.Default;
		await cut.InvokeAsync(cut.Instance.Refresh);

		var render = Assert.Single(tracking.EventsFor<Counter<TurnedOnLater>>());
		Assert.Equal((RenderVerdict.FirstRender, 1), (render.Verdict, render.Triggers.StateHasChangedCalls));
	}

	[Fact]
	public async Task A_warning_names_the_component_before_it_has_a_tracked_render()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { Enabled = false });
		using var _ = bunit;
		var cut = bunit.Render<Counter<WarnedAbout>>();

		tracking.Options = TestTrackingOptions.Default;
		await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(cut.Instance.Refresh));
		await cut.InvokeAsync(() => { });

		Assert.Equal("Counter<WarnedAbout>", Assert.Single(tracking.Warnings).ComponentName);
		Assert.Empty(tracking.Failures);
	}

	private static async Task AssertBuiltOnceItIsTracked<TCase>(TrackingOptions untracked)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(untracked);
		using var _ = bunit;
		var cut = bunit.Render<Counter<TCase>>();
		await cut.InvokeAsync(cut.Instance.Refresh);
		// Off the renderer's thread, Blazor throws. The warning is posted to it; work queued after that runs once it's done.
		await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(cut.Instance.Refresh));
		await cut.InvokeAsync(() => { });
		Assert.False(IsCatalogBuiltFor(cut.Instance));

		tracking.Options = TestTrackingOptions.Default;
		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.True(IsCatalogBuiltFor(cut.Instance));
		Assert.Single(tracking.EventsFor<Counter<TCase>>());
	}

	[Fact]
	public async Task A_component_whose_fields_cannot_be_read_still_draws_the_render_tracking_was_turned_on_for()
	{
		var component = DefineComponentWithAMissingFieldType("UnreadableAndTurnedOnLater");
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { Enabled = false });
		using var _ = bunit;

		await AssertRendersTwice(bunit, component, betweenRenders: () => tracking.Options = TestTrackingOptions.Default);

		var failure = Assert.Single(tracking.Failures);
		Assert.Equal((TrackingFailure.Setup, component), (failure.Failure, failure.ComponentType));
	}

	private static async Task AssertRendersTwice(BunitContext bunit, Type component, Action? betweenRenders = null)
	{
		var cut = bunit.Render(builder =>
		{
			builder.OpenComponent(0, component);
			builder.CloseComponent();
		});
		var instance = cut.FindComponent<CounterBase>().Instance;
		betweenRenders?.Invoke();
		await cut.InvokeAsync(instance.Refresh);

		cut.MarkupMatches("2");
	}

	/// <summary>
	/// A component with a field of a type that can't be found, as when the assembly it's in wasn't deployed. Blazor never
	/// looks at a component's fields, so it renders.
	/// </summary>
	private static Type DefineComponentWithAMissingFieldType(string name)
	{
		var module = AssemblyBuilder.DefineDynamicAssembly(new(name), AssemblyBuilderAccess.Run).DefineDynamicModule(name);
		var neverCreated = module.DefineType("Missing", TypeAttributes.Public);
		var component = module.DefineType(name, TypeAttributes.Public, typeof(CounterBase));
		component.DefineDefaultConstructor(MethodAttributes.Public);
		component.DefineField("_missing", neverCreated, FieldAttributes.Private);
		return component.CreateType();
	}

	private static bool IsCatalogBuiltFor(object instance) => Catalogs(null).TryGetValue(instance.GetType(), out _);

	[UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "_catalogs")]
	private static extern ref ConditionalWeakTable<Type, TrackedFieldCatalog> Catalogs(TrackedFieldCatalog? owner);

	private sealed class NothingRegistered;

	private sealed class TurnedOff;

	private sealed class FilteredOut;

	private sealed class TrackedFromTheStart;

	private sealed class TurnedOnLater;

	private sealed class WarnedAbout;

	/// <summary>Passes itself to the page in it, as a layout does with a <c>CascadingValue</c>, and its type.</summary>
	private sealed class FilteredOutLayout : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<CascadingValue<FilteredOutLayout>>(0);
			builder.AddComponentParameter(1, "Value", this);
			builder.AddComponentParameter(
				2,
				"ChildContent",
				(RenderFragment)(
					content =>
					{
						content.OpenComponent<Page>(0);
						content.AddComponentParameter(1, nameof(Page.LayoutType), GetType());
						content.CloseComponent();
					}
				)
			);
			builder.CloseComponent();
		}
	}

	private sealed class Page : TrackedComponentBase
	{
		[CascadingParameter]
		public FilteredOutLayout? Layout { get; set; }

		[Parameter]
		public Type? LayoutType { get; set; }
	}

	private sealed class Counter<TCase> : CounterBase;

	/// <summary>Shows how many times it has rendered.</summary>
	public abstract class CounterBase : TrackedComponentBase
	{
		private int _renders;

		public void Refresh() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, ++_renders);
	}
}
