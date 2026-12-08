using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// A type can be loaded while the type of one of its fields can't, when that one's assembly wasn't deployed. An object of
/// it could hold anything, so its member is "can't tell". It's inspected and logged once, and every render is reported.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public class UnreadableTypeTests
{
	/// <summary>A failure is logged once per component type, and several tests render the same one.</summary>
	public UnreadableTypeTests() => TrackedFieldCatalog.ClearCache(null);

	[Theory]
	[InlineData(typeof(object))]
	[InlineData(typeof(IPlain))]
	[InlineData(typeof(Plain))]
	[InlineData(null)]
	public void A_parameter_can_hold_one_or_be_declared_as_one(Type? declaredType)
	{
		var value = CreateUnreadable(isSealed: declaredType is null);
		Run(nameof(AssertParameterIsCannotTell), typeof(Receiver<>).MakeGenericType(declaredType ?? value.GetType()), value);
	}

	[Theory]
	[InlineData(typeof(Box<>))]
	[InlineData(typeof(ValueTuple<>))]
	public void One_can_be_inside_a_record_or_a_struct(Type wrapper)
	{
		var value = CreateUnreadable(isSealed: true);
		AssertParameterIsCannotTell<Receiver<object>>(Activator.CreateInstance(wrapper.MakeGenericType(value.GetType()), value)!);
	}

	[Fact]
	public void A_captured_attribute_can_hold_one() => AssertParameterIsCannotTell<WithAttributes>(CreateUnreadable());

	[Fact]
	public void A_captured_attribute_is_logged_when_only_the_component_renders()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<WithAttributes>(p => p.AddUnmatched("data-value", CreateUnreadable()));

		AssertOwnRendersAreCannotTell(cut, tracking, fields: ["Attributes"]);
	}

	[Fact]
	public void An_item_in_a_collection_too_long_to_copy_whole_is_logged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var plain = Enumerable.Repeat(new Plain(), ValueComparer.MaxCollectionItems);
		bunit.ComponentFactories.Add(new Holder<List<Plain>>([(Plain)CreateUnreadable(), .. plain]));

		AssertOwnRendersAreCannotTell(bunit.Render<Holder<List<Plain>>>(), tracking, fields: ["Value"]);
	}

	[Fact]
	public void An_item_the_parent_passes_and_the_component_replaces_is_logged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		List<Plain> passed = [(Plain)CreateUnreadable()];
		var cut = bunit.Render<Replacing>(p => p.Add(c => c.Items, passed));

		AssertLoggedOnce(tracking, CountLoadFailures(() => cut.Render(p => p.Add(c => c.Items, passed))));
	}

	[Fact]
	public void A_new_equal_one_in_a_member_declared_as_an_interface_is_logged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var value = (IPlain)CreateUnreadable();
		bunit.ComponentFactories.Add(new Holder<IPlain>(value));
		var cut = bunit.Render<Holder<IPlain>>();

		void Replace() => cut.Instance.Value = (IPlain)Activator.CreateInstance(value.GetType())!;
		AssertOwnRendersAreCannotTell(cut, tracking, fields: ["Value"], beforeEach: Replace);
	}

	[Theory]
	[InlineData(nameof(Shelf.Field))]
	[InlineData(nameof(Shelf.ReadOnly))]
	[InlineData(nameof(Shelf.ByValue))]
	[InlineData(nameof(Shelf.Items))]
	public void A_field_or_an_item_in_a_collection_can_be_one(string member)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var unreadable = (Plain)CreateUnreadable();
		bunit.ComponentFactories.Add(new Shelf(name => name == member ? unreadable : new Plain()));

		AssertOwnRendersAreCannotTell(bunit.Render<Shelf>(), tracking, fields: [member]);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void A_service_can_be_one_and_it_and_a_field_can_be_declared_as_one(bool isDeclaredAsOne)
	{
		var service = CreateUnreadable(isSealed: isDeclaredAsOne);
		Run(nameof(AssertServiceIsCannotTell), isDeclaredAsOne ? service.GetType() : typeof(Plain), service);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Two_equal_objects_that_hold_one_can_be_compared(bool isSettableToo)
	{
		var unreadable = CreateUnreadable(isSettableToo: isSettableToo).GetType();
		Drawing Draw() => new((Plain)Activator.CreateInstance(unreadable)!);

		Assert.True(ValueComparer.AreEqual(Draw(), Draw(), ComparisonMode.Value));
		Assert.False(ValueComparer.CannotChangeInPlace(typeof(Drawing)));
	}

	[Fact]
	public void Code_that_takes_or_returns_one_is_compared_without_inspecting_it() =>
		Run(nameof(AssertCodeIsCompared), CreateUnreadable(isSealed: true).GetType());

	private static void AssertCodeIsCompared<T>()
	{
		AssertReplacingIsNecessary<Func<T?>>(() => default, () => default);
		AssertReplacingIsNecessary<RenderFragment<T>>(_ => _ => { }, _ => _ => { });
		AssertReplacingIsNecessary<EventCallback<T>>(new(null, () => { }), new(null, () => { }));
		AssertReplacingIsNecessary<Expression<Func<T?>>>(() => default, () => default);
	}

	private static void AssertReplacingIsNecessary<TCode>(TCode passed, TCode own)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Receiver<TCode>>(p => p.Add(c => c.Value, passed));

		var thrown = CountLoadFailures(() =>
		{
			cut.Instance.Value = own;
			cut.InvokeAsync(cut.Instance.Refresh);
		});

		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<Receiver<TCode>>().Verdict);
		Assert.Equal(0, thrown);
		Assert.Empty(tracking.Failures);
	}

	private static void AssertParameterIsCannotTell<TComponent>(object value)
		where TComponent : Counter
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Value"] = value });
		var cut = bunit.Render<TComponent>(builder =>
		{
			builder.OpenComponent<TComponent>(0);
			builder.AddComponentParameter(1, "Value", value);
			builder.CloseComponent();
		});
		void PassAgain() => cut.InvokeAsync(() => ((IComponent)cut.Instance).SetParametersAsync(parameters));

		PassAgain();
		var thrown = CountLoadFailures(PassAgain);
		cut.Instance.Count++;
		cut.InvokeAsync(cut.Instance.Refresh);

		var renders = tracking.EventsFor<TComponent>();
		Assert.Equal(
			[RenderReason.None, RenderReason.ParameterCannotBeCompared, RenderReason.ParameterCannotBeCompared, RenderReason.None],
			renders.Select(e => e.Reason)
		);
		Assert.Equal(nameof(Counter.Count), Assert.Single(renders[3].StateChanges).Name);
		AssertLoggedOnce(tracking, thrown);
	}

	private static void AssertServiceIsCannotTell<TService>(object service)
		where TService : class
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddSingleton((TService)service);

		string[] fields = typeof(TService).IsSealed ? ["Unset"] : [];
		AssertOwnRendersAreCannotTell(bunit.Render<Consumer<TService>>(), tracking, fields, "Service");
	}

	private static void AssertOwnRendersAreCannotTell<TComponent>(
		IRenderedComponent<TComponent> cut,
		RecordingTrackingContext tracking,
		string[] fields,
		string? service = null,
		Action? beforeEach = null
	)
		where TComponent : Counter
	{
		void Refresh()
		{
			beforeEach?.Invoke();
			cut.InvokeAsync(cut.Instance.Refresh);
		}

		Refresh();
		var thrown = CountLoadFailures(Refresh);

		var renders = tracking.EventsFor<TComponent>();
		Assert.Equal([RenderReason.None, RenderReason.UnobservedState, RenderReason.UnobservedState], renders.Select(e => e.Reason));
		Assert.Equal(fields, renders[2].UnobservedFields);
		Assert.Equal(service is null ? [] : [service], renders[2].UnobservedServices);
		AssertLoggedOnce(tracking, thrown);
	}

	private static void AssertLoggedOnce(RecordingTrackingContext tracking, int thrownAtALaterRender)
	{
		Assert.Equal(0, thrownAtALaterRender);
		var (failure, _, exception) = Assert.Single(tracking.Failures);
		Assert.Equal(TrackingFailure.State, failure);
		Assert.IsType<TypeLoadException>(exception);
	}

	/// <summary>Calls one of the methods above for a type only known at run time.</summary>
	private static void Run(string method, Type typeArgument, params object[] arguments) =>
		typeof(UnreadableTypeTests)
			.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!
			.MakeGenericMethod(typeArgument)
			.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null);

	/// <summary>How often a type failed to load on this thread, caught or not. bUnit renders on the thread that asks.</summary>
	private static int CountLoadFailures(Action render)
	{
		var thread = Environment.CurrentManagedThreadId;
		var count = 0;
		void Count(object? sender, FirstChanceExceptionEventArgs e) =>
			count += e.Exception is TypeLoadException && Environment.CurrentManagedThreadId == thread ? 1 : 0;

		AppDomain.CurrentDomain.FirstChanceException += Count;
		render();
		AppDomain.CurrentDomain.FirstChanceException -= Count;
		return count;
	}

	/// <summary>An object of a new type, so nothing is known about it yet, with a field of a type that can't be found.</summary>
	private static object CreateUnreadable(bool isSealed = false, bool isSettableToo = false)
	{
		var module = AssemblyBuilder.DefineDynamicAssembly(new("Unreadable"), AssemblyBuilderAccess.Run).DefineDynamicModule("Main");
		var type = module.DefineType("Unreadable", TypeAttributes.Public | (isSealed ? TypeAttributes.Sealed : 0), typeof(Plain));
		if (isSettableToo)
			type.DefineField("Settable", typeof(int), FieldAttributes.Public);
		type.DefineField("_missing", module.DefineType("Missing"), FieldAttributes.Private | FieldAttributes.InitOnly);
		return Activator.CreateInstance(type.CreateType())!;
	}

	public interface IPlain;

	/// <summary>Public, so a type in another assembly can derive from it. It can't change, so only the object itself gives one away.</summary>
	public record Plain : IPlain;

	private sealed record Box<T>(T Value);

	private sealed record Drawing(Plain Main);

	private abstract class Counter : TrackedComponentBase
	{
		public int Count { get; set; }

		public void Refresh() => StateHasChanged();
	}

	private sealed class Receiver<T> : Counter
	{
		[Parameter]
		public T? Value { get; set; }
	}

	private sealed class WithAttributes : Counter
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public IReadOnlyDictionary<string, object>? Attributes { get; set; }
	}

	private sealed class Consumer<TService> : Counter
	{
		public TService? Unset { get; set; }

		[Inject]
		public TService Service { get; set; } = default!;
	}

	/// <summary>Shows another list than it's passed, with one more item each time.</summary>
	private sealed class Replacing : Counter
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<Plain> Items { get; set; } = [];

		protected override void OnParametersSet() => Items = [.. Enumerable.Repeat(new Plain(), ++Count)];
	}

	private sealed class Holder<T>(T value) : Counter
	{
		[TrackState(TrackCollectionContents = true)]
		public T Value = value;
	}

	/// <summary>Every way to hold one in a field.</summary>
	private sealed class Shelf(Func<string, Plain> valueFor) : Counter
	{
		public readonly Plain ReadOnly = valueFor(nameof(ReadOnly));

		public Plain Field = valueFor(nameof(Field));

		[TrackState]
		public Plain ByValue = valueFor(nameof(ByValue));

		[TrackState(TrackCollectionContents = true)]
		public List<Plain> Items = [new(), valueFor(nameof(Items))];
	}
}
