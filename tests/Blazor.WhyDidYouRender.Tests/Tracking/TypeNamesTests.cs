using System.Reflection;
using System.Reflection.Emit;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class TypeNamesTests
{
	[Theory]
	[InlineData(typeof(List<string>[]), "List<String>[]")]
	[InlineData(typeof(List<string>[][]), "List<String>[][]")]
	[InlineData(typeof(List<string>[,]), "List<String>[,]")]
	[InlineData(typeof(Dictionary<string, List<int>[]>), "Dictionary<String, List<Int32>[]>")]
	public void An_array_of_a_generic_type_has_the_types_arguments(Type type, string expected) =>
		Assert.Equal(expected, TypeNames.Of(type));

	[Theory]
	[InlineData(typeof(Grid<string>.Row), "Grid<String>.Row")]
	[InlineData(typeof(Grid<string>.Row.Cell<int>), "Grid<String>.Row.Cell<Int32>")]
	[InlineData(typeof(Grid<>.Row.Cell<>), "Grid<T>.Row.Cell<TValue>")]
	[InlineData(typeof(Grid<string>.Row[]), "Grid<String>.Row[]")]
	[InlineData(typeof(Dictionary<string, int>.KeyCollection), "Dictionary<String, Int32>.KeyCollection")]
	public void A_type_nested_in_a_generic_one_leaves_that_one_its_arguments(Type type, string expected) =>
		Assert.Equal(expected, TypeNames.Of(type));

	/// <summary>These are in logs and telemetry already.</summary>
	[Theory]
	[InlineData(typeof(int[,][]), "Int32[][,]")]
	[InlineData(typeof(int?), "Nullable<Int32>")]
	[InlineData(typeof((int, string)), "ValueTuple<Int32, String>")]
	[InlineData(typeof(Broken<int>), "Broken<Int32>")]
	[InlineData(typeof(TypeNamesTests), "TypeNamesTests")]
	public void Other_names_stay_short_and_as_dotnet_has_them(Type type, string expected) => Assert.Equal(expected, TypeNames.Of(type));

	[Fact]
	public void A_value_whose_own_code_throws_prints_its_generic_arguments_too() =>
		Assert.Equal("(Broken<Int32>)", RenderEventFormatter.FormatValue(new Broken<int>()));

	[Fact]
	public async Task A_render_and_a_warning_name_a_component_alike()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;

		var cut = bunit.Render<Grid<string>.Row>();
		await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(cut.Instance.Refresh));
		await cut.InvokeAsync(() => { });

		Assert.Equal("Grid<String>.Row", tracking.LastFor<Grid<string>.Row>().ComponentName);
		Assert.Equal("Grid<String>.Row", Assert.Single(tracking.Warnings).ComponentName);
	}

	[Fact]
	public void An_event_named_after_its_argument_has_the_arguments_generic_arguments()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<OrderForm>();

		cut.Find("button").Click();

		Assert.Equal(["List<Int32>"], tracking.LastFor<OrderForm>().Triggers.Events);
	}

	/// <summary>C# gives a nested type all of its outer type's parameters. The runtime doesn't ask for that.</summary>
	[Fact]
	public void A_type_with_fewer_parameters_than_the_one_it_is_nested_in_has_its_own_name()
	{
		var module = AssemblyBuilder.DefineDynamicAssembly(new("Emitted"), AssemblyBuilderAccess.Run).DefineDynamicModule("Emitted");
		var outer = module.DefineType("Outer`2");
		outer.DefineGenericParameters("T1", "T2");
		var inner = outer.DefineNestedType("Inner`1", TypeAttributes.NestedPublic);
		inner.DefineGenericParameters("T");
		outer.CreateType();

		Assert.Equal("Inner<Int32>[]", TypeNames.Of(inner.CreateType().MakeGenericType(typeof(int)).MakeArrayType()));
	}

	/// <summary>Passes a callback with no handler, which still tells this component, its receiver, when it's invoked.</summary>
	private sealed class OrderForm : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<Picker>(0);
			builder.AddComponentParameter(
				1,
				nameof(Picker.OnPick),
				EventCallback.Factory.Create<List<int>>(this, (Action<List<int>>)null!)
			);
			builder.CloseComponent();
		}
	}

	private sealed class Picker : ComponentBase
	{
		[Parameter]
		public EventCallback<List<int>> OnPick { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => OnPick.InvokeAsync([1])));
			builder.CloseElement();
		}
	}

	private static class Grid<T>
	{
		public sealed class Row : TrackedComponentBase
		{
			public void Refresh() => StateHasChanged();

			public sealed class Cell<TValue>;
		}
	}

	private sealed class Broken<T> : IFormattable
	{
		public string ToString(string? format, IFormatProvider? formatProvider) => throw new InvalidOperationException("user code");
	}
}
