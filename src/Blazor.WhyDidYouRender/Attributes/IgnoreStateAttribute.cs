namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Leaves a field or property out: the tracker doesn't compare it, and doesn't count it as something it can't see into.
/// Use it for members that don't change what the component shows. On a <c>[Parameter]</c>, what the parent passes is still
/// compared, and its values still printed.
/// </summary>
/// <remarks>
/// <code>
/// [IgnoreState("Only a cache")]
/// private readonly Dictionary&lt;int, Order&gt; _cache = [];
/// </code>
/// On an <c>[Inject]</c> property, it says the service doesn't change what the component shows, so the service
/// doesn't keep the component's renders from being called avoidable. An <c>@inject</c> directive can't take an
/// attribute, so declare the service in <c>@code</c>:
/// <code>
/// [Inject, IgnoreState]
/// private NavigationManager Navigation { get; set; } = default!;
/// </code>
/// Leave it off if the component shows something from the service, like <c>Navigation.Uri</c>.
/// On a primary constructor's parameter, it says the same about a service the component gets that way (.NET 9 and
/// later). Another constructor with a parameter of the same name has to mark it too. Without a primary constructor, put
/// it on the field the service is kept in: on the parameter it does nothing.
/// <code>
/// public class OrderList([IgnoreState] NavigationManager navigation) : TrackedComponentBase
/// </code>
/// On a <c>[Parameter]</c>, it only stops the tracker from watching the parameter between renders, for a value the component
/// sets itself or an object that's changed in place. Only mark one that doesn't change what the component shows, or a
/// render that shows such a change can be called avoidable. For one it shows, use immutable values, or mark a collection
/// <c>[TrackState(TrackCollectionContents = true)]</c> instead.
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public sealed partial class IgnoreStateAttribute : Attribute
{
	/// <summary>A note for whoever reads the code. WhyDidYouRender doesn't show it.</summary>
	public string? Reason { get; }

	/// <summary>
	/// Initializes a new instance of the <see cref="IgnoreStateAttribute"/> class.
	/// </summary>
	public IgnoreStateAttribute() { }

	/// <summary>
	/// Initializes a new instance of the <see cref="IgnoreStateAttribute"/> class with a reason.
	/// </summary>
	/// <param name="reason">The reason why this field should be excluded from state tracking.</param>
	public IgnoreStateAttribute(string reason)
	{
		Reason = reason;
	}
}
