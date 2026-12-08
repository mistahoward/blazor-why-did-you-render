using System.Collections;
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
	public async Task State_is_compared_as_if_the_option_were_not_set()
	{
		await AssertState(new Filter("a"), new Filter("a"), RenderVerdict.Avoidable);
		await AssertState(new Filter("a"), new Filter("b"), RenderVerdict.Necessary);
		await AssertState("a", "a", RenderVerdict.Avoidable);
	}

	[Fact]
	public void A_parameter_is_compared_as_if_the_option_were_not_set()
	{
		AssertParameter(new Filter("a"), new Filter("a"), ParameterChangeKind.EqualValue, RenderVerdict.Avoidable);
		AssertParameter("a", "a", ParameterChangeKind.Unchanged, RenderVerdict.Avoidable);
	}

	[Fact]
	public void A_lazy_sequence_or_a_mutable_object_is_still_cannot_tell()
	{
		var numbers = new List<int>();
		var query = new Query(() => numbers);
		AssertParameter(query, query, ParameterChangeKind.CannotCompare, RenderVerdict.Undetermined);

		var settings = new Settings();
		AssertParameter(settings, settings, ParameterChangeKind.CannotCompare, RenderVerdict.Undetermined);

		Assert.False(ValueComparer.CollectionCopyShowsEveryChange(typeof(Query)));
		Assert.False(ValueComparer.CollectionCopyShowsEveryChange(typeof(Settings)));
	}

	private static async Task AssertState<T>(T before, T after, RenderVerdict expected)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<StateHolder<T>>();
		await Show(before);

		await Show(after);
		Assert.Equal(expected, tracking.LastFor<StateHolder<T>>().Verdict);
		await Show(after);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<StateHolder<T>>().Verdict);

		Task Show(T value) => cut.InvokeAsync(() => cut.Instance.Show(value));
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

	private sealed class Settings
	{
		public int Level { get; set; }
	}

	/// <summary>Immutable by its fields, but what it lists can change.</summary>
	private sealed class Query(Func<IEnumerable<int>> run) : IEnumerable<int>
	{
		private readonly Func<IEnumerable<int>> _run = run;

		public IEnumerator<int> GetEnumerator() => _run().GetEnumerator();

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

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
