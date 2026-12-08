using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;

#pragma warning disable BL0007 // Parameters with their own get and set are what this tests.

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>What the parent changes is listed once, also when more than one member of the component shows the same change.</summary>
public class ParameterListedOnceTests
{
	[Fact]
	public Task With_a_field_of_the_same_name() => AssertIsListedOnceAsync<HiddenByField>();

	[Fact]
	public Task With_new_properties_of_the_same_name() => AssertIsListedOnceAsync<HiddenTwice>();

	[Fact]
	public Task With_a_tracked_override() => AssertIsListedOnceAsync<TrackedOverride>();

	[Fact]
	public Task With_a_hand_written_property_and_the_field_behind_it() => AssertIsListedOnceAsync<HandWritten<string>>();

	[Fact]
	public Task With_a_field_behind_an_override_and_one_behind_what_it_overrides() => AssertIsListedOnceAsync<HandWrittenTwice>();

	private static async Task AssertIsListedOnceAsync<T>()
		where T : Holder
	{
		using var child = new Child<T>("a");
		AssertChanged(await child.PassAsync("b"), "Value changed", "Value: a → b");
	}

	[Fact]
	public async Task A_new_property_with_a_value_of_its_own_stays_listed()
	{
		using var child = new Child<HiddenByProperty>("a");
		child.Instance.WhenParametersAreSet = () => child.Instance.Value = "b";

		var render = await child.PassAsync("b");

		Assert.Contains(new FieldChange("Value", "a", "b"), render.StateChanges);
	}

	[Fact]
	public async Task What_the_component_makes_of_the_value_stays_listed()
	{
		using var child = new Child<HandWritten<string>>("a");
		child.Instance.WhenParametersAreSet = () => child.Instance.Value += "!";

		AssertChanged(await child.PassAsync("b"), "Value, Value and _value changed", "Value: a → b", "Value: a → b!", "_value: a → b!");
	}

	[Fact]
	public async Task What_the_component_changed_before_the_parent_stays_listed()
	{
		using var child = new Child<HandWritten<string>>("a");
		child.Instance.Value = "b";

		AssertChanged(await child.PassAsync("c"), "Value, Value and _value changed", "Value: b → c", "Value: a → c", "_value: a → c");
	}

	[Fact]
	public async Task A_value_the_component_puts_back_after_the_parent_passed_another_stays_listed()
	{
		using var child = new Child<HandWritten<string>>("a");
		child.Instance.IsRendered = false;
		await child.PassAsync("b");
		child.Instance.IsRendered = true;
		child.Instance.WhenParametersAreSet = () => child.Instance.Value = "b";

		var render = await child.PassAsync("c");

		Assert.Equal(["Value", "_value"], render.StateChanges.Select(c => c.Name));
	}

	[Fact]
	public async Task A_field_that_shows_the_only_change_stays_listed()
	{
		using var child = new Child<HandWritten<Version>>(new Version(1, 0));

		var render = await child.PassAsync(new Version(1, 0));

		Assert.Equal(ParameterChangeKind.EqualValue, Assert.Single(render.Triggers.Parameters).Kind);
		AssertChanged(render, "_value changed", "_value: 1.0 → 1.0", "Value: 1.0 → 1.0");
	}

	[Fact]
	public async Task A_copy_beside_a_property_the_compiler_made_a_field_for_stays_listed()
	{
		using var own = new Child<Copying>("a");
		using var inherited = new Child<CopyingWithIndexers>("a");

		AssertChanged(await own.PassAsync("b"), "Value and _value changed", "Value: a → b", "_value: a → b");
		AssertChanged(await inherited.PassAsync("b"), "Value and _value changed", "Value: a → b", "_value: a → b");
	}

	private static void AssertChanged(RenderEvent render, string headline, params string[] rows)
	{
		var view = RenderEventFormatter.Format(render, TestTrackingOptions.Default);
		Assert.Equal((RenderVerdict.Necessary, headline), (render.Verdict, view.Headline));
		Assert.Equal(rows, view.Changes.Select(c => $"{c.Name}: {c.Previous} → {c.Current}".Replace("\"", "")));
	}

	/// <summary>A component whose parent passes it <c>Value</c>, by name, since the property can be hidden.</summary>
	private sealed class Child<T> : IDisposable
		where T : Holder
	{
		private readonly BunitContext _bunit;
		private readonly RecordingTrackingContext _tracking;
		private readonly IRenderedComponent<T> _cut;

		public Child(object first)
		{
			(_bunit, _tracking) = RecordingTrackingContext.Create();
			_cut = _bunit.Render<T>(builder =>
			{
				builder.OpenComponent<T>(0);
				builder.AddComponentParameter(1, "Value", first);
				builder.CloseComponent();
			});
		}

		public T Instance => _cut.Instance;

		public async Task<RenderEvent> PassAsync(object value)
		{
			var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Value"] = value });
			await _cut.InvokeAsync(() => ((IComponent)Instance).SetParametersAsync(parameters));
			Assert.Empty(_tracking.Failures);
			return _tracking.LastFor<T>();
		}

		public void Dispose() => _bunit.Dispose();
	}

	private abstract class Holder : TrackedComponentBase
	{
		[IgnoreState]
		public Action? WhenParametersAreSet { get; set; }

		[IgnoreState]
		public bool IsRendered { get; set; } = true;

		protected override void OnParametersSet() => WhenParametersAreSet?.Invoke();

		protected override bool ShouldRender() => IsRendered;
	}

	private class Base<T> : Holder
	{
		[Parameter]
		public virtual T? Value { get; set; }
	}

	private sealed class HiddenByField : Base<string>
	{
		public new string Value = "a";
	}

	private class HiddenByProperty : Base<string>
	{
		public new string Value { get; set; } = "a";
	}

	private sealed class HiddenTwice : HiddenByProperty
	{
		public new string Value { get; set; } = "a";
	}

	private sealed class TrackedOverride : Base<string>
	{
		[TrackState]
		public override string? Value
		{
			get => base.Value;
			set => base.Value = value;
		}
	}

	private class HandWritten<T> : Holder
	{
		private T? _value;

		[Parameter, TrackState]
		public virtual T? Value
		{
			get => _value;
			set => _value = value;
		}
	}

	private sealed class HandWrittenTwice : HandWritten<string>
	{
		private string? value;

		public override string? Value
		{
			get => value;
			set => base.Value = this.value = value;
		}
	}

	private sealed class Copying : Holder
	{
		private string? _value;

		[Parameter]
		public string? Value { get; set; }

		protected override void OnParametersSet() => _value = Value;
	}

	/// <summary>Its indexers have the parameter's name too, so looking for a property by that name alone would throw.</summary>
	private sealed class CopyingWithIndexers : Base<string>
	{
		private string? _value;

		[IndexerName("Value")]
		public char this[int index] => _value![index];

		[IndexerName("Value")]
		public char this[Index index] => _value![index];

		protected override void OnParametersSet() => _value = Value;
	}
}
