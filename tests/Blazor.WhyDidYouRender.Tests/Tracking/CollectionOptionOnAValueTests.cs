using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary><c>[TrackState(TrackCollectionContents = true)]</c> on something that isn't a collection.</summary>
public class CollectionOptionOnAValueTests
{
	[Fact]
	public void State_is_compared_as_if_the_option_were_not_set()
	{
		AssertState(new Filter("a"), new Filter("a"), RenderVerdict.Avoidable);
		AssertState(new Filter("a"), new Filter("b"), RenderVerdict.Necessary);
		AssertState("a", "a", RenderVerdict.Avoidable);
	}

	[Fact]
	public void A_parameter_is_compared_as_if_the_option_were_not_set()
	{
		AssertParameter(new Filter("a"), new Filter("a"), ParameterChangeKind.EqualValue, RenderVerdict.Avoidable);
		AssertParameter("a", "a", ParameterChangeKind.Unchanged, RenderVerdict.Avoidable);
	}

	private static void AssertState<T>(T before, T after, RenderVerdict expected)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<StateHolder<T>>();
		Show(before);

		Show(after);
		Assert.Equal(expected, tracking.LastFor<StateHolder<T>>().Verdict);
		Show(after);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<StateHolder<T>>().Verdict);

		void Show(T value) => cut.InvokeAsync(() => cut.Instance.Show(value));
	}

	private static void AssertParameter<T>(T before, T after, ParameterChangeKind expectedKind, RenderVerdict expected)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Receiver<T>>(p => p.Add(c => c.Value, before));

		cut.Render(p => p.Add(c => c.Value, after));

		var render = tracking.LastFor<Receiver<T>>();
		Assert.Equal((expectedKind, expected), (Assert.Single(render.Triggers.Parameters).Kind, render.Verdict));
	}

	private sealed record Filter(string Text);

	private sealed class StateHolder<T> : TrackedComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private T? _value;

		public void Show(T value)
		{
			_value = value;
			StateHasChanged();
		}
	}

	private sealed class Receiver<T> : TrackedComponentBase
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public T? Value { get; set; }
	}
}
