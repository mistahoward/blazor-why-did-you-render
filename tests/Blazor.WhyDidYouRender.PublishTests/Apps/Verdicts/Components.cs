using Blazor.WhyDidYouRender.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.JSInterop;

namespace Verdicts;

public abstract class Scenario : TrackedComponentBase
{
	protected Scenario() => Latest = this;

	/// <summary>The renderer doesn't hand out the component it creates.</summary>
	public static Scenario? Latest { get; private set; }

	public Task RenderAgainAsync(bool afterChange) =>
		InvokeAsync(() =>
		{
			if (afterChange)
				Change();
			StateHasChanged();
		});

	protected virtual void Change() { }
}

public sealed class InField<T> : Scenario
	where T : IValue<T>
{
	private T _value = T.Create();

	protected override void Change() => _value = _value.Change();

	protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _value.Text);
}

public sealed class AsParameter<T> : Scenario
	where T : IValue<T>
{
	private T _value = T.Create();

	protected override void Change() => _value = _value.Change();

	protected override void BuildRenderTree(RenderTreeBuilder builder)
	{
		builder.OpenComponent<Child<T>>(0);
		builder.AddComponentParameter(1, nameof(Child<T>.Value), _value);
		builder.CloseComponent();
	}
}

public sealed class Child<T> : TrackedComponentBase
	where T : IValue<T>
{
	[Parameter]
	public T Value { get; set; } = default!;

	protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Value.Text);
}

public sealed class RefersToItself : Scenario
{
	private DotNetObjectReference<RefersToItself>? _self;

	protected override void OnInitialized() => _self = DotNetObjectReference.Create(this);

	protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _self is null ? "nothing" : "itself");
}
