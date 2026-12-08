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

	private abstract class Holder : TrackedComponentBase;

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
}
