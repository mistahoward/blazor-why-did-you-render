using System.Collections;
using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class ValueComparerTests
{
	private enum Color
	{
		Red,
		Blue,
	}

	[Theory]
	[InlineData(typeof(int))]
	[InlineData(typeof(string))]
	[InlineData(typeof(decimal))]
	[InlineData(typeof(Color))]
	[InlineData(typeof(DateOnly))]
	[InlineData(typeof(TimeOnly))]
	[InlineData(typeof(Guid))]
	[InlineData(typeof(int?))]
	[InlineData(typeof(Color?))]
	public void Simple_types_include_enums_dates_times_and_nullables(Type type) => Assert.True(ValueComparer.IsSimpleType(type));

	[Theory]
	[InlineData(typeof(object))]
	[InlineData(typeof(List<int>))]
	[InlineData(typeof(PlainClass))]
	[InlineData(typeof(PointRecord))]
	public void Collections_classes_and_records_are_not_simple(Type type) => Assert.False(ValueComparer.IsSimpleType(type));

	[Fact]
	public void Boxed_values_compare_by_value_even_in_reference_mode()
	{
		// v3 compared boxed enums and structs by reference, so they always looked changed.
		Assert.True(ValueComparer.AreEqual(42, 42, ComparisonMode.Reference));
		Assert.True(ValueComparer.AreEqual(Color.Blue, Color.Blue, ComparisonMode.Reference));
		Assert.True(ValueComparer.AreEqual(new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30), ComparisonMode.Reference));
		Assert.False(ValueComparer.AreEqual(Color.Red, Color.Blue, ComparisonMode.Reference));
	}

	[Fact]
	public void Strings_compare_by_value()
	{
		var built = string.Concat("ab", "c");

		Assert.True(ValueComparer.AreEqual("abc", built, ComparisonMode.Value));
	}

	[Fact]
	public void Reference_mode_treats_an_equal_new_instance_as_a_change()
	{
		Assert.False(ValueComparer.AreEqual(new PointRecord(1, 2), new PointRecord(1, 2), ComparisonMode.Reference));
	}

	[Fact]
	public void Value_mode_uses_record_equality()
	{
		Assert.True(ValueComparer.AreEqual(new PointRecord(1, 2), new PointRecord(1, 2), ComparisonMode.Value));
		Assert.False(ValueComparer.AreEqual(new PointRecord(1, 2), new PointRecord(1, 3), ComparisonMode.Value));
	}

	[Fact]
	public void Value_mode_uses_IEquatable_even_without_an_Equals_override()
	{
		Assert.True(ValueComparer.AreEqual(new EquatableOnly(7), new EquatableOnly(7), ComparisonMode.Value));
		Assert.False(ValueComparer.AreEqual(new EquatableOnly(7), new EquatableOnly(8), ComparisonMode.Value));
	}

	public static TheoryData<object, object> EqualValuesHoldingSomethingElse() =>
		new()
		{
			{ new IdOnlyClass(1, "Ada"), new IdOnlyClass(1, "Grace") },
			{ new IdOnlyClass(1, null), new IdOnlyClass(1, "Ada") },
			{ new IdOnlyStruct(1, "Ada"), new IdOnlyStruct(1, "Grace") },
			{ new DerivedFromIdOnly(1, "Ada", 36), new DerivedFromIdOnly(1, "Grace", 36) },
			{ Tuple.Create(new IdOnlyStruct(1, "Ada")), Tuple.Create(new IdOnlyStruct(1, "Grace")) },
			{ Tuple.Create(_ada, _ada), Tuple.Create(new IdOnlyClass(1, "Ada"), new IdOnlyClass(1, "Grace")) },
			{ 1.5m, 1.50m },
			{ 0.0, -0.0 },
			{ 0f, -0f },
			{ (Half)0f, (Half)(-0f) },
			{ _noon.DateTime, _noon.UtcDateTime },
			{ new Reading(1.5m, 0, default), new Reading(1.50m, 0, default) },
			{ new Reading(null, 0, default), new Reading(null, -0.0, default) },
			{ new Reading(null, 0, _noon.DateTime), new Reading(null, 0, _noon.UtcDateTime) },
			{ _noon, _noon.ToOffset(TimeSpan.FromHours(1)) },
			{ new Uri("https://example.com/#a"), new Uri("https://example.com/#b") },
			{ new UriHolder(new Uri("HTTPS://example.com/a")), new UriHolder(new Uri("https://example.com/a")) },
		};

	[Theory]
	[MemberData(nameof(EqualValuesHoldingSomethingElse))]
	public void Value_mode_does_not_take_Equals_at_its_word(object previous, object current)
	{
		Assert.True(previous.Equals(current));
		Assert.False(ValueComparer.AreEqual(previous, current, ComparisonMode.Value));
	}

	public static TheoryData<object, object> NewInstancesHoldingTheSame() =>
		new()
		{
			{ new IdOnlyClass(1, "Ada"), new IdOnlyClass(1, string.Concat("A", "da")) },
			{ new IdOnlyStruct(1, null), new IdOnlyStruct(1, null) },
			{ new NoFields(), new NoFields() },
			{ new Uri("https://example.com/a"), new Uri("https://example.com/a") },
			{ new Version(4, 0, 1), new Version(4, 0, 1) },
			{ _noon, new DateTimeOffset(_noon.DateTime, _noon.Offset) },
			{ _noon.DateTime, new DateTime(_noon.Ticks) },
			{ double.NaN, -double.NaN },
			{ float.NaN, -float.NaN },
			{ Half.NaN, -Half.NaN },
			{ new Reading(1.5m, double.NaN, default), new Reading(1.5m, -double.NaN, default) },
			{ System.Drawing.Color.FromArgb(1, 2, 3), System.Drawing.Color.FromArgb(1, 2, 3) },
			{ new ArrayHolder(_numbers, typeof(int)), new ArrayHolder(_numbers, typeof(int)) },
		};

	[Theory]
	[MemberData(nameof(NewInstancesHoldingTheSame))]
	public void Value_mode_finds_new_instances_that_hold_the_same_equal(object previous, object current) =>
		Assert.True(ValueComparer.AreEqual(previous, current, ComparisonMode.Value));

	[Fact]
	public void Value_mode_keeps_values_unequal_when_their_own_Equals_says_so() =>
		Assert.False(ValueComparer.AreEqual(new NeverEqual(1), new NeverEqual(1), ComparisonMode.Value));

	[Fact]
	public void Value_mode_gets_through_a_long_chain_that_ends_in_a_cycle()
	{
		static Link Chain(int last) => Enumerable.Range(0, 100_000).Aggregate(new Link(last, null), (next, i) => new Link(i, next));

		Assert.True(ValueComparer.AreEqual(Chain(-1), Chain(-1), ComparisonMode.Value));
		Assert.False(ValueComparer.AreEqual(Chain(-1), Chain(-2), ComparisonMode.Value));
	}

	[Fact]
	public void Value_mode_falls_back_to_reference_equality_for_types_without_value_equality()
	{
		var instance = new PlainClass();

		Assert.True(ValueComparer.AreEqual(instance, instance, ComparisonMode.Value));
		Assert.False(ValueComparer.AreEqual(new PlainClass(), new PlainClass(), ComparisonMode.Value));
	}

	[Fact]
	public void Values_of_different_types_are_never_equal()
	{
		Assert.False(ValueComparer.AreEqual(1, 1L, ComparisonMode.Value));
	}

	[Fact]
	public void Null_equals_only_null()
	{
		Assert.True(ValueComparer.AreEqual(null, null, ComparisonMode.Value));
		Assert.False(ValueComparer.AreEqual(null, "x", ComparisonMode.Value));
		Assert.False(ValueComparer.AreEqual("x", null, ComparisonMode.Value));
	}

	[Fact]
	public void Collection_mode_sees_an_item_changed_in_place()
	{
		var items = new List<int> { 1, 2, 3 };
		var before = ValueComparer.Capture(items, ComparisonMode.Collection);

		items[1] = 20;
		var after = ValueComparer.Capture(items, ComparisonMode.Collection);

		Assert.False(ValueComparer.AreEqual(before, after, ComparisonMode.Collection));
	}

	[Fact]
	public void Collection_mode_sees_an_item_added_in_place()
	{
		var items = new List<string> { "a" };
		var before = ValueComparer.Capture(items, ComparisonMode.Collection);

		items.Add("b");

		Assert.False(ValueComparer.AreEqual(before, ValueComparer.Capture(items, ComparisonMode.Collection), ComparisonMode.Collection));
	}

	[Fact]
	public void Collection_mode_treats_unchanged_and_empty_collections_as_equal()
	{
		// v3 restored an empty List<T> as a T[] and called every empty list "changed".
		var items = new List<int> { 1, 2 };
		var empty = new List<int>();

		Assert.True(
			ValueComparer.AreEqual(
				ValueComparer.Capture(items, ComparisonMode.Collection),
				ValueComparer.Capture(items, ComparisonMode.Collection),
				ComparisonMode.Collection
			)
		);
		Assert.True(
			ValueComparer.AreEqual(
				ValueComparer.Capture(empty, ComparisonMode.Collection),
				ValueComparer.Capture(new List<int>(), ComparisonMode.Collection),
				ComparisonMode.Collection
			)
		);
	}

	[Fact]
	public void Collection_mode_compares_elements_by_value()
	{
		var before = ValueComparer.Capture(new[] { new PointRecord(1, 1) }, ComparisonMode.Collection);
		var after = ValueComparer.Capture(new[] { new PointRecord(1, 1) }, ComparisonMode.Collection);

		Assert.True(ValueComparer.AreEqual(before, after, ComparisonMode.Collection));
	}

	[Fact]
	public void Collection_mode_sees_an_element_that_is_equal_but_prints_differently()
	{
		var before = ValueComparer.Capture(new[] { 1.5m }, ComparisonMode.Collection);
		var after = ValueComparer.Capture(new[] { 1.50m }, ComparisonMode.Collection);

		Assert.False(ValueComparer.AreEqual(before, after, ComparisonMode.Collection));
	}

	[Fact]
	public void Collection_mode_copies_sets_and_dictionaries()
	{
		var set = new HashSet<int> { 1 };
		var map = new Dictionary<string, int> { ["a"] = 1 };
		var setBefore = ValueComparer.Capture(set, ComparisonMode.Collection);
		var mapBefore = ValueComparer.Capture(map, ComparisonMode.Collection);

		set.Add(2);
		map["a"] = 2;

		Assert.False(ValueComparer.AreEqual(setBefore, ValueComparer.Capture(set, ComparisonMode.Collection), ComparisonMode.Collection));
		Assert.False(ValueComparer.AreEqual(mapBefore, ValueComparer.Capture(map, ComparisonMode.Collection), ComparisonMode.Collection));
	}

	[Fact]
	public void Collection_mode_caps_what_it_copies_but_keeps_the_full_count()
	{
		var big = Enumerable.Range(0, ValueComparer.MaxCollectionItems + 5).ToList();

		var snapshot = Assert.IsType<CollectionSnapshot>(ValueComparer.Capture(big, ComparisonMode.Collection));

		Assert.Equal(ValueComparer.MaxCollectionItems, snapshot.Items.Length);
		Assert.Equal(big.Count, snapshot.Count);
		Assert.True(snapshot.IsTruncated);
	}

	public static TheoryData<PullCountingSequence> HugeCollections() =>
		[
			new PullCountingReadOnlyCollection(1_000_000),
			new PullCountingGenericCollection(1_000_000),
			new PullCountingCollection(1_000_000),
		];

	[Theory]
	[MemberData(nameof(HugeCollections))]
	public void Collection_mode_stops_enumerating_at_the_cap_and_takes_the_count_from_the_collection(PullCountingSequence collection)
	{
		var snapshot = Assert.IsType<CollectionSnapshot>(ValueComparer.Capture(collection, ComparisonMode.Collection));

		// One past the cap, to learn whether there is more than the copy holds.
		Assert.Equal(ValueComparer.MaxCollectionItems + 1, collection.Pulled);
		Assert.Equal(Enumerable.Range(0, ValueComparer.MaxCollectionItems).Cast<object?>(), snapshot.Items);
		Assert.Equal(1_000_000, snapshot.Count);
	}

	[Fact]
	public void A_copy_cut_off_at_the_cap_is_truncated_even_when_the_collection_under_reports_its_count()
	{
		var collection = new PullCountingReadOnlyCollection(2_000, reportedCount: ValueComparer.MaxCollectionItems);

		var snapshot = Assert.IsType<CollectionSnapshot>(ValueComparer.Capture(collection, ComparisonMode.Collection));

		Assert.True(snapshot.IsTruncated);
	}

	[Fact]
	public void A_collection_of_exactly_the_cap_is_copied_whole()
	{
		var snapshot = Assert.IsType<CollectionSnapshot>(
			ValueComparer.Capture(Enumerable.Range(0, ValueComparer.MaxCollectionItems).ToList(), ComparisonMode.Collection)
		);

		Assert.Equal(ValueComparer.MaxCollectionItems, snapshot.Count);
		Assert.False(snapshot.IsTruncated);
	}

	[Fact]
	public void Collection_mode_sees_an_item_added_past_the_cap()
	{
		var items = Enumerable.Range(0, ValueComparer.MaxCollectionItems + 5).ToHashSet();
		var before = ValueComparer.Capture(items, ComparisonMode.Collection);

		Assert.True(ValueComparer.AreEqual(before, ValueComparer.Capture(items, ComparisonMode.Collection), ComparisonMode.Collection));
		items.Add(-1);
		Assert.False(ValueComparer.AreEqual(before, ValueComparer.Capture(items, ComparisonMode.Collection), ComparisonMode.Collection));
	}

	[Fact]
	public void Collection_mode_never_enumerates_a_lazy_sequence()
	{
		var sequence = new CountingSequence();

		var captured = ValueComparer.Capture(sequence, ComparisonMode.Collection);

		Assert.Same(sequence, captured);
		Assert.Equal(0, sequence.Enumerations);
	}

	[Fact]
	public void Capture_returns_the_value_itself_outside_collection_mode()
	{
		var items = new List<int> { 1 };

		Assert.Same(items, ValueComparer.Capture(items, ComparisonMode.Value));
		Assert.Same(items, ValueComparer.Capture(items, ComparisonMode.Reference));
	}

	[Theory]
	[InlineData(typeof(string))]
	[InlineData(typeof(int))]
	[InlineData(typeof(PointRecord))]
	[InlineData(typeof(ReadonlyHolder))]
	[InlineData(typeof(Action))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableList<int>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableArray<string>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableList<PointRecord>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableDictionary<string, int>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableHashSet<int>))]
	[InlineData(typeof(Uri))]
	[InlineData(typeof(Node))]
	public void Types_that_cannot_change_in_place_are_immutable(Type type) => Assert.True(ValueComparer.IsImmutable(type));

	[Theory]
	[InlineData(typeof(object))]
	[InlineData(typeof(int[]))]
	[InlineData(typeof(List<int>))]
	[InlineData(typeof(SettableField))]
	[InlineData(typeof(SettableRecord))]
	[InlineData(typeof(RecordHoldingAList))]
	[InlineData(typeof(IReadOnlyList<int>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableList<SettableField>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableArray<SettableRecord>))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableList<int>.Builder))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableArray<int>.Builder))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableDictionary<string, int>.Builder))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableHashSet<int>.Builder))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableSortedSet<int>.Builder))]
	[InlineData(typeof(System.Collections.Immutable.ImmutableSortedDictionary<int, int>.Builder))]
	public void Types_that_can_change_in_place_are_mutable(Type type) => Assert.False(ValueComparer.IsImmutable(type));

	[Theory]
	[InlineData(typeof(List<string>))]
	[InlineData(typeof(string[]))]
	[InlineData(typeof(Dictionary<string, int>))]
	[InlineData(typeof(HashSet<PointRecord>))]
	[InlineData(typeof(ICollection<string>))]
	[InlineData(typeof(IReadOnlyList<int>))]
	public void A_copy_of_a_collection_of_immutable_elements_shows_every_change(Type type) =>
		Assert.True(ValueComparer.CollectionCopyShowsEveryChange(type));

	[Theory]
	[InlineData(typeof(List<SettableField>))]
	[InlineData(typeof(SettableRecord[]))]
	[InlineData(typeof(Dictionary<string, SettableField>))]
	[InlineData(typeof(ArrayList))]
	[InlineData(typeof(IEnumerable<string>))]
	public void A_copy_misses_changes_inside_mutable_or_unknown_elements_and_lazy_sequences_are_never_copied(Type type) =>
		Assert.False(ValueComparer.CollectionCopyShowsEveryChange(type));

	private sealed class PlainClass;

	private sealed record PointRecord(int X, int Y);

	private sealed class SettableField
	{
		public int Count { get; set; }
	}

	private sealed record SettableRecord
	{
		public int X { get; set; }
	}

	private sealed record RecordHoldingAList(List<int> Items);

	private sealed class ReadonlyHolder(string name, PointRecord point)
	{
		private readonly string _name = name;
		private readonly PointRecord _point = point;

		public string Describe() => $"{_name} {_point}";
	}

	/// <summary>Refers to its own type: judged by its other fields, not stuck in a loop.</summary>
	private sealed class Node(int value, Node? next)
	{
		private readonly int _value = value;
		private readonly Node? _next = next;

		public int Sum() => _value + (_next?.Sum() ?? 0);
	}

	private sealed class EquatableOnly(int value) : IEquatable<EquatableOnly>
	{
		public int Value { get; } = value;

		public bool Equals(EquatableOnly? other) => other is not null && other.Value == Value;

#pragma warning disable CS0659 // Deliberately IEquatable<T> only, to prove the comparer doesn't rely on Equals(object).
	}
#pragma warning restore CS0659

	private static readonly DateTimeOffset _noon = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

	private static readonly System.Collections.Immutable.ImmutableArray<int> _numbers = [1, 2];

	private static readonly IdOnlyClass _ada = new(1, "Ada");

	private sealed record Reading(decimal? Amount, double Change, DateTime At);

	private class IdOnlyClass(int id, string? name)
	{
		private readonly int _id = id;
		private readonly string? _name = name;

		public override bool Equals(object? obj) => obj is IdOnlyClass other && other._id == _id;

		public override int GetHashCode() => _id;

		public override string ToString() => $"{_id} {_name}";
	}

	/// <summary>What differs is private to the base type.</summary>
	private sealed class DerivedFromIdOnly(int id, string name, int age) : IdOnlyClass(id, name)
	{
		public int Age { get; } = age;
	}

	private readonly record struct IdOnlyStruct(int Id, string? Name)
	{
		public bool Equals(IdOnlyStruct other) => other.Id == Id;

		public override int GetHashCode() => Id;
	}

	private sealed record NoFields;

	private sealed record UriHolder(Uri Address);

	private sealed record ArrayHolder(System.Collections.Immutable.ImmutableArray<int> Items, Type ItemType);

	private sealed record NeverEqual(int Id)
	{
		public bool Equals(NeverEqual? other) => false;

		public override int GetHashCode() => Id;
	}

	/// <summary>The last link refers to itself, and its Equals compares nothing.</summary>
	private sealed record Link
	{
		private readonly int _value;
		private readonly Link _next;

		public Link(int value, Link? next) => (_value, _next) = (value, next ?? this);

		public override string ToString() => ReferenceEquals(_next, this) ? $"{_value}, last" : $"{_value}";

		public bool Equals(Link? other) => other is not null;

		public override int GetHashCode() => 0;
	}

	/// <summary>Counts how many items were pulled from it, so a test can see where enumerating stopped.</summary>
	public abstract class PullCountingSequence(int length, int? reportedCount) : IEnumerable<int>
	{
		public int Count { get; } = reportedCount ?? length;

		public int Pulled { get; private set; }

		public IEnumerator<int> GetEnumerator()
		{
			for (var i = 0; i < length; i++)
			{
				Pulled++;
				yield return i;
			}
		}

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

		public override string ToString() => GetType().Name;
	}

	public sealed class PullCountingReadOnlyCollection(int length, int? reportedCount = null)
		: PullCountingSequence(length, reportedCount),
			IReadOnlyCollection<int>;

	public sealed class PullCountingCollection(int length, int? reportedCount = null)
		: PullCountingSequence(length, reportedCount),
			ICollection
	{
		public bool IsSynchronized => false;

		public object SyncRoot => this;

		public void CopyTo(Array array, int index) => throw new NotSupportedException();
	}

	public sealed class PullCountingGenericCollection(int length, int? reportedCount = null)
		: PullCountingSequence(length, reportedCount),
			ICollection<int>
	{
		public bool IsReadOnly => true;

		public void Add(int item) => throw new NotSupportedException();

		public void Clear() => throw new NotSupportedException();

		public bool Contains(int item) => throw new NotSupportedException();

		public void CopyTo(int[] array, int arrayIndex) => throw new NotSupportedException();

		public bool Remove(int item) => throw new NotSupportedException();
	}

	private sealed class CountingSequence : IEnumerable<int>
	{
		public int Enumerations { get; private set; }

		public IEnumerator<int> GetEnumerator()
		{
			Enumerations++;
			yield return 1;
		}

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
