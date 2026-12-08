using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// <c>[TrackState(TrackCollectionContents = true)]</c> copies a collection's items, so what else the collection holds can
/// change without the copy showing it.
/// </summary>
public class CollectionWithItsOwnStateTests
{
	public static TheoryData<IReadOnlyCollection<string>> CollectionsWithATotal() =>
		[
			new PagedList { Total = 1 },
			new PageWithoutABase { Total = 1 },
			new PageAroundAnother(new PagedList { Total = 1 }),
			new PageAroundAnother(new PageAroundAnother(new PagedList { Total = 1 })),
		];

	[Theory]
	[MemberData(nameof(CollectionsWithATotal))]
	public void State_whose_total_changes_in_place_is_cannot_tell(IReadOnlyCollection<string> items)
	{
		using var pager = new TrackedPager(items);

		var render = pager.Refresh(() => ((IHasTotal)items).Total = 2);

		Assert.Equal("2", pager.Markup);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["_items"], render.UnobservedFields);
	}

	[Fact]
	public void A_collection_with_a_total_replaced_by_one_without_is_cannot_tell()
	{
		using var pager = new TrackedPager(new PagedList { Total = 1 });

		Assert.Equal(RenderVerdict.Undetermined, pager.Refresh(() => pager.Items = new List<string>()).Verdict);
		Assert.Equal("no total", pager.Markup);
		Assert.Equal(RenderVerdict.Avoidable, pager.Refresh(() => { }).Verdict);
	}

	[Fact]
	public void A_parameter_whose_total_changes_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PagerParameter>(p => p.Add(c => c.Items, new PagedList { Total = 1 }));

		cut.Render(p => p.Add(c => c.Items, new PagedList { Total = 2 }));
		AssertCannotCompare();

		cut.Render(p => p.Add(c => c.Items, []));
		AssertCannotCompare();

		void AssertCannotCompare()
		{
			var render = tracking.LastFor<PagerParameter>();
			Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		}
	}

	[Fact]
	public void A_BlockingCollection_that_takes_no_more_items_is_cannot_tell()
	{
		AssertCannotTell(new BlockingCollection<string>());
		AssertCannotTell(new Jobs());

		static void AssertCannotTell(BlockingCollection<string> queue)
		{
			using var pager = new TrackedPager(queue);
			Assert.Equal("open", pager.Markup);

			Assert.Equal(RenderReason.UnobservedState, pager.Refresh(queue.CompleteAdding).Reason);
			Assert.Equal("completed", pager.Markup);
		}
	}

	private static string TotalOf(object? items) =>
		items switch
		{
			IHasTotal { Total: var total } => $"{total}",
			BlockingCollection<string> queue => queue.IsAddingCompleted ? "completed" : "open",
			_ => "no total",
		};

	public static TheoryData<Type, object> CollectionsThatAreOnlyTheirItems()
	{
		string[] items = ["b", "a"];
		var map = items.ToDictionary(item => item, _ => 1, StringComparer.OrdinalIgnoreCase);
		var changeable = new ObservableCollection<string>(items);
		IReadOnlyList<string> fromExpression = ["b", "a"];
		IReadOnlyList<string> fromOneItem = ["a"];
		IReadOnlyCollection<string> fromSpread = [.. items.Where(item => item != "c")];
		return new()
		{
			{ typeof(string[]), items },
			{ typeof(List<string>), new List<string>(items) },
			{ typeof(HashSet<string>), new HashSet<string>(items, StringComparer.OrdinalIgnoreCase) },
			{ typeof(SortedSet<string>), new SortedSet<string>(items, StringComparer.OrdinalIgnoreCase) },
			{ typeof(Dictionary<string, int>), map },
			{ typeof(Dictionary<string, int>.KeyCollection), map.Keys },
			{ typeof(SortedDictionary<string, int>), new SortedDictionary<string, int>(map) },
			{ typeof(SortedList<string, int>), new SortedList<string, int>(map) },
			{ typeof(Queue<string>), new Queue<string>(items) },
			{ typeof(Stack<string>), new Stack<string>(items) },
			{ typeof(LinkedList<string>), new LinkedList<string>(items) },
			{ typeof(Collection<string>), new Collection<string>(items) },
			{ typeof(ObservableCollection<string>), changeable },
			{ typeof(ReadOnlyCollection<string>), items.AsReadOnly() },
			{ typeof(ReadOnlyObservableCollection<string>), new ReadOnlyObservableCollection<string>(changeable) },
			{ typeof(ReadOnlyDictionary<string, int>), map.AsReadOnly() },
			{ typeof(ConcurrentDictionary<string, int>), new ConcurrentDictionary<string, int>(map) },
			{ typeof(ConcurrentQueue<string>), new ConcurrentQueue<string>(items) },
			{ typeof(ConcurrentStack<string>), new ConcurrentStack<string>(items) },
			{ typeof(ConcurrentBag<string>), new ConcurrentBag<string>(items) },
			{ typeof(ImmutableArray<string>), items.ToImmutableArray() },
			{ typeof(ImmutableList<string>), items.ToImmutableList() },
			{ typeof(ImmutableHashSet<string>), items.ToImmutableHashSet() },
			{ typeof(ImmutableSortedSet<string>), items.ToImmutableSortedSet() },
			{ typeof(ImmutableDictionary<string, int>), map.ToImmutableDictionary() },
			{ typeof(ImmutableSortedDictionary<string, int>), map.ToImmutableSortedDictionary() },
			{ typeof(FrozenSet<string>), items.ToFrozenSet() },
			{ typeof(FrozenDictionary<string, int>), map.ToFrozenDictionary() },
			{ typeof(IReadOnlyList<string>), fromExpression },
			{ typeof(IReadOnlyList<string>), fromOneItem },
			{ typeof(IReadOnlyCollection<string>), fromSpread },
			{ typeof(TagList), new TagList() },
			{ typeof(ICollection<string>), new TagsByName() },
		};
	}

	[Theory]
	[MemberData(nameof(CollectionsThatAreOnlyTheirItems))]
	public Task A_collection_with_nothing_but_its_items_still_gets_a_verdict(Type declaredType, object items)
	{
		var assert = new Func<object, Task>(AssertAvoidableWhenNothingChanged<object>).Method.GetGenericMethodDefinition();
		return (Task)assert.MakeGenericMethod(declaredType).Invoke(null, [items])!;
	}

	private static async Task AssertAvoidableWhenNothingChanged<T>(T items)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Holder<T>>(p => p.Add(c => c.Passed, items));

		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Holder<T>>().Verdict);

		cut.Render(p => p.Add(c => c.Passed, items));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Holder<T>>().Verdict);
		Assert.Empty(tracking.Failures);
	}

	private interface IHasTotal
	{
		int Total { get; set; }
	}

	private sealed class PagedList : List<string>, IHasTotal
	{
		public int Total { get; set; }
	}

	private sealed class PageWithoutABase : IReadOnlyCollection<string>, IHasTotal
	{
		public int Total { get; set; }

		public int Count => 0;

		public IEnumerator<string> GetEnumerator() => Enumerable.Empty<string>().GetEnumerator();

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	/// <summary>Has no fields of its own, but hands on what the list it wraps holds.</summary>
	private sealed class PageAroundAnother(IList<string> page) : Collection<string>(page), IHasTotal
	{
		public int Total
		{
			get => ((IHasTotal)Items).Total;
			set => ((IHasTotal)Items).Total = value;
		}
	}

	private sealed class Jobs : BlockingCollection<string>;

	private sealed class TagList : List<string>
	{
		public string Joined => string.Join(", ", this);
	}

	private sealed class TagsByName : KeyedCollection<string, string>
	{
		protected override string GetKeyForItem(string item) => item;
	}

	private sealed class Holder<T> : TrackedComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private T? _items;

		[Parameter, TrackState(TrackCollectionContents = true)]
		public T? Passed { get; set; }

		public void Refresh() => StateHasChanged();

		protected override void OnInitialized() => _items = Passed;
	}

	private sealed class TrackedPager : IDisposable
	{
		private readonly BunitContext _bunit;
		private readonly RecordingTrackingContext _tracking;
		private readonly IRenderedComponent<Pager> _cut;

		public TrackedPager(IReadOnlyCollection<string> items)
		{
			(_bunit, _tracking) = RecordingTrackingContext.Create();
			_cut = _bunit.Render<Pager>();
			Refresh(() => Items = items);
		}

		public IReadOnlyCollection<string>? Items
		{
			set => _cut.Instance.Show(value);
		}

		public string Markup => _cut.Markup;

		public RenderEvent Refresh(Action change)
		{
			// Waited for, not awaited: the constructor calls this too. An exception in there still fails the test.
			_cut.InvokeAsync(() =>
				{
					change();
					_cut.Instance.Refresh();
				})
				.GetAwaiter()
				.GetResult();
			Assert.Empty(_tracking.Failures);
			return _tracking.LastFor<Pager>();
		}

		public void Dispose() => _bunit.Dispose();
	}

	private sealed class Pager : TrackedComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private IReadOnlyCollection<string>? _items;

		public void Show(IReadOnlyCollection<string>? items) => _items = items;

		public void Refresh() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, TotalOf(_items));
	}

	private sealed class PagerParameter : TrackedComponentBase
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<string>? Items { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, TotalOf(Items));
	}
}
